using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using WebBanking.Api.Data;
using WebBanking.Api.Data.Entities;
using WebBanking.Api.Services.Interfaces;
using WebBanking.Contracts.Transfers;
using WebBanking.Tests.Infrastructure;

namespace WebBanking.Tests.Tests;

public sealed class TransfersApiTests
    : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    private readonly ApiFactory _factory;
    private readonly HttpClient _client;

    public TransfersApiTests(PostgresFixture postgres)
    {
        _factory = new ApiFactory(postgres.ConnectionString);
        _client = _factory.CreateClient();
    }

    public async Task InitializeAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();

        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        await db.Database.MigrateAsync();
    }

    public Task DisposeAsync()
    {
        _client.Dispose();
        _factory.Dispose();
        return Task.CompletedTask;
    }

    [Fact]
    public async Task PostTransfer_ValidRequest_Returns201ReceiptAndUpdatesBalances()
    {
        var sender = await CreateUserAsync(Role.Customer);
        var recipient = await CreateUserAsync(Role.Customer);

        var fromAccount = await CreateAccountAsync(sender.Id, "GR1601101250000000012300695", 500.00m);
        var toAccount = await CreateAccountAsync(recipient.Id, "GR9608100010000001234567890", 100.00m);

        var token = await CreateTokenAsync(sender);

        var request = new TransferRequest
        {
            FromAccountId = fromAccount.Id,
            ToIban = toAccount.Iban,
            Amount = 125.50m,
            Description = "Ενοίκιο Δεκεμβρίου"
        };

        var response = await SendPostTransferAsync(token, request);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var receipt = await response.Content.ReadFromJsonAsync<TransactionDto>();
        Assert.NotNull(receipt);
        Assert.True(receipt.Id > 0);
        Assert.Equal(fromAccount.Id, receipt.FromAccountId);
        Assert.Equal(fromAccount.Iban, receipt.FromIban);
        Assert.Equal(toAccount.Id, receipt.ToAccountId);
        Assert.Equal(toAccount.Iban, receipt.ToIban);
        Assert.Equal(125.50m, receipt.Amount);
        Assert.Equal("Ενοίκιο Δεκεμβρίου", receipt.Description);
        Assert.Equal(DateTimeKind.Utc, receipt.CreatedAt.Kind);

        var (senderBalance, recipientBalance) = await ReadBalancesAsync(fromAccount.Id, toAccount.Id);
        Assert.Equal(374.50m, senderBalance);
        Assert.Equal(225.50m, recipientBalance);

        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var ledgerRow = await db.Transactions.AsNoTracking().SingleAsync(t => t.Id == receipt.Id);
        Assert.Equal(fromAccount.Id, ledgerRow.FromAccountId);
        Assert.Equal(toAccount.Id, ledgerRow.ToAccountId);
        Assert.Equal(125.50m, ledgerRow.Amount);
    }

    [Fact]
    public async Task PostTransfer_WithoutToken_ReturnsUnauthorized()
    {
        var response = await _client.PostAsJsonAsync(
            "/api/transfers",
            new TransferRequest
            {
                FromAccountId = 1,
                ToIban = "GR1601101250000000012300695",
                Amount = 10m
            });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task PostTransfer_WithAdminToken_ReturnsForbidden()
    {
        var admin = await CreateUserAsync(Role.Admin);
        var token = await CreateTokenAsync(admin);

        var response = await SendPostTransferAsync(
            token,
            new TransferRequest
            {
                FromAccountId = 1,
                ToIban = "GR1601101250000000012300695",
                Amount = 10m
            });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Theory]
    [InlineData("garbage")]
    [InlineData("tampered-signature")]
    public async Task PostTransfer_WithInvalidToken_ReturnsUnauthorized(string kind)
    {
        var user = await CreateUserAsync(Role.Customer);

        var token = kind == "garbage"
            ? "not-a-jwt"
            : TamperSignature(await CreateTokenAsync(user));

        var response = await SendPostTransferAsync(
            token,
            new TransferRequest
            {
                FromAccountId = 1,
                ToIban = "GR1601101250000000012300695",
                Amount = 10m
            });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData(0, "GR1601101250000000012300695", 10, "ok")]
    [InlineData(-1, "GR1601101250000000012300695", 10, "ok")]
    [InlineData(1, "", 10, "ok")]
    [InlineData(1, "   ", 10, "ok")]
    [InlineData(1, "GR1601101250000000012300695", 0, "ok")]
    [InlineData(1, "GR1601101250000000012300695", -5, "ok")]
    [InlineData(1, "GR1601101250000000012300695", 1000000.01, "ok")]
    public async Task PostTransfer_InvalidDto_ReturnsBadRequest(
        int fromAccountId,
        string toIban,
        double amount,
        string description)
    {
        var user = await CreateUserAsync(Role.Customer);
        var token = await CreateTokenAsync(user);

        var response = await SendPostTransferAsync(
            token,
            new TransferRequest
            {
                FromAccountId = fromAccountId,
                ToIban = toIban,
                Amount = (decimal)amount,
                Description = description
            });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task PostTransfer_DescriptionOver200Chars_ReturnsBadRequest()
    {
        var user = await CreateUserAsync(Role.Customer);
        var token = await CreateTokenAsync(user);

        var response = await SendPostTransferAsync(
            token,
            new TransferRequest
            {
                FromAccountId = 1,
                ToIban = "GR1601101250000000012300695",
                Amount = 10m,
                Description = new string('a', 201)
            });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task PostTransfer_AccountOwnedByAnotherUser_ReturnsNotFoundAndLeavesBalancesUnchanged()
    {
        var owner = await CreateUserAsync(Role.Customer);
        var attacker = await CreateUserAsync(Role.Customer);
        var recipient = await CreateUserAsync(Role.Customer);

        var ownersAccount = await CreateAccountAsync(owner.Id, "GR1601101250000000011111111", 400m);
        var recipientAccount = await CreateAccountAsync(recipient.Id, "GR9608100010000002222222222", 50m);

        var attackerToken = await CreateTokenAsync(attacker);

        var response = await SendPostTransferAsync(
            attackerToken,
            new TransferRequest
            {
                FromAccountId = ownersAccount.Id,
                ToIban = recipientAccount.Iban,
                Amount = 100m,
                Description = "Unauthorized attempt"
            });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);

        await AssertErrorMessageAsync(response);

        var (ownerBalance, recipientBalance) = await ReadBalancesAsync(ownersAccount.Id, recipientAccount.Id);
        Assert.Equal(400m, ownerBalance);
        Assert.Equal(50m, recipientBalance);
        Assert.Equal(0, await CountLedgerRowsAsync(ownersAccount.Id));
    }

    [Fact]
    public async Task PostTransfer_UnknownRecipientIban_ReturnsNotFound()
    {
        var sender = await CreateUserAsync(Role.Customer);
        var fromAccount = await CreateAccountAsync(sender.Id, "GR1601101250000000033333333", 300m);
        var token = await CreateTokenAsync(sender);

        var response = await SendPostTransferAsync(
            token,
            new TransferRequest
            {
                FromAccountId = fromAccount.Id,
                ToIban = "GR1601101250000000099999999",
                Amount = 50m,
                Description = "Missing recipient"
            });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        await AssertErrorMessageAsync(response);
        Assert.Equal(300m, (await ReadBalancesAsync(fromAccount.Id, fromAccount.Id)).From);
        Assert.Equal(0, await CountLedgerRowsAsync(fromAccount.Id));
    }

    [Fact]
    public async Task PostTransfer_InsufficientFunds_ReturnsUnprocessableAndLeavesBalancesUnchanged()
    {
        var sender = await CreateUserAsync(Role.Customer);
        var recipient = await CreateUserAsync(Role.Customer);

        var fromAccount = await CreateAccountAsync(sender.Id, "GR1601101250000000044444444", 25m);
        var toAccount = await CreateAccountAsync(recipient.Id, "GR9608100010000005555555555", 10m);

        var token = await CreateTokenAsync(sender);

        var response = await SendPostTransferAsync(
            token,
            new TransferRequest
            {
                FromAccountId = fromAccount.Id,
                ToIban = toAccount.Iban,
                Amount = 100m,
                Description = "Too large"
            });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        await AssertErrorMessageAsync(response);

        var (senderBalance, recipientBalance) = await ReadBalancesAsync(fromAccount.Id, toAccount.Id);
        Assert.Equal(25m, senderBalance);
        Assert.Equal(10m, recipientBalance);
        Assert.Equal(0, await CountLedgerRowsAsync(fromAccount.Id));
    }

    [Fact]
    public async Task PostTransfer_SameAccount_ReturnsBadRequest()
    {
        var sender = await CreateUserAsync(Role.Customer);
        var account = await CreateAccountAsync(sender.Id, "GR1601101250000000066666666", 200m);
        var token = await CreateTokenAsync(sender);

        var response = await SendPostTransferAsync(
            token,
            new TransferRequest
            {
                FromAccountId = account.Id,
                ToIban = account.Iban,
                Amount = 50m,
                Description = "Self transfer"
            });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        await AssertErrorMessageAsync(response);
        Assert.Equal(200m, (await ReadBalancesAsync(account.Id, account.Id)).From);
        Assert.Equal(0, await CountLedgerRowsAsync(account.Id));
    }

    [Fact]
    public async Task PostTransfer_NonExistentSourceAccount_ReturnsNotFound()
    {
        var sender = await CreateUserAsync(Role.Customer);
        var recipient = await CreateUserAsync(Role.Customer);
        var toAccount = await CreateAccountAsync(recipient.Id, "GR9608100010000007777777777", 10m);
        var token = await CreateTokenAsync(sender);

        var response = await SendPostTransferAsync(
            token,
            new TransferRequest
            {
                FromAccountId = int.MaxValue,
                ToIban = toAccount.Iban,
                Amount = 5m,
                Description = "Missing source"
            });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        await AssertErrorMessageAsync(response);
        Assert.Equal(10m, (await ReadBalancesAsync(toAccount.Id, toAccount.Id)).To);
    }

    [Fact]
    public async Task PostTransfer_LowercaseRecipientIbanWithSpaces_IsNormalizedAndSucceeds()
    {
        var sender = await CreateUserAsync(Role.Customer);
        var recipient = await CreateUserAsync(Role.Customer);
        var fromAccount = await CreateAccountAsync(sender.Id, "GR1601101250000000088888888", 80m);
        var toAccount = await CreateAccountAsync(recipient.Id, "GR9608100010000008888888888", 0m);
        var token = await CreateTokenAsync(sender);

        var response = await SendPostTransferAsync(
            token,
            new TransferRequest
            {
                FromAccountId = fromAccount.Id,
                ToIban = $"  {toAccount.Iban.ToLowerInvariant()}  ",
                Amount = 30m
            });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var (senderBalance, recipientBalance) = await ReadBalancesAsync(fromAccount.Id, toAccount.Id);
        Assert.Equal(50m, senderBalance);
        Assert.Equal(30m, recipientBalance);
    }

    // Business-rule failures return { "message": "..." } so the client can show it.
    private static async Task AssertErrorMessageAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadFromJsonAsync<ErrorBody>();
        Assert.False(string.IsNullOrWhiteSpace(body?.Message));
    }

    private sealed record ErrorBody(string? Message);

    private async Task<int> CountLedgerRowsAsync(int accountId)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Transactions.CountAsync(t => t.FromAccountId == accountId || t.ToAccountId == accountId);
    }

    private static string TamperSignature(string token)
    {
        var parts = token.Split('.');
        var signature = parts[2].ToCharArray();
        signature[0] = signature[0] == 'A' ? 'B' : 'A';
        parts[2] = new string(signature);
        return string.Join('.', parts);
    }

    private async Task<HttpResponseMessage> SendPostTransferAsync(string token, TransferRequest payload)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/transfers")
        {
            Content = JsonContent.Create(payload)
        };

        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        return await _client.SendAsync(request);
    }

    private async Task<string> CreateTokenAsync(User user)
    {
        await using var scope = _factory.Services.CreateAsyncScope();

        var tokens = scope.ServiceProvider.GetRequiredService<IJwtTokenService>();

        return tokens.GenerateToken(user).Token;
    }

    private async Task<User> CreateUserAsync(Role role)
    {
        await using var scope = _factory.Services.CreateAsyncScope();

        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var passwordHasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<User>>();

        var user = new User
        {
            Username = $"transfers-{Guid.NewGuid():N}",
            Role = role
        };

        user.PasswordHash = passwordHasher.HashPassword(user, "Some-password-123");

        db.Users.Add(user);

        await db.SaveChangesAsync();

        return user;
    }

    private async Task<Account> CreateAccountAsync(int userId, string iban, decimal balance)
    {
        await using var scope = _factory.Services.CreateAsyncScope();

        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var account = new Account
        {
            UserId = userId,
            Iban = iban,
            Balance = balance,
            Currency = "EUR"
        };

        db.Accounts.Add(account);

        await db.SaveChangesAsync();

        return account;
    }

    private async Task<(decimal From, decimal To)> ReadBalancesAsync(int fromId, int toId)
    {
        await using var scope = _factory.Services.CreateAsyncScope();

        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var from = await db.Accounts.AsNoTracking().SingleAsync(a => a.Id == fromId);
        var to = await db.Accounts.AsNoTracking().SingleAsync(a => a.Id == toId);

        return (from.Balance, to.Balance);
    }
}
