using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using WebBanking.Api.Data;
using WebBanking.Api.Data.Entities;
using WebBanking.Api.Services.Interfaces;
using WebBanking.Contracts.Transfers;
using WebBanking.Tests.Infrastructure;

namespace WebBanking.Tests.Tests;

// KAN-38: rollback and concurrent transfers through POST /api/transfers,
// against the real API (WebApplicationFactory) and a PostgreSQL Testcontainer.
// Nothing in the application is replaced: the rollback failure comes from PostgreSQL itself.
public sealed class TransfersApiRollbackAndConcurrencyTests
    : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    // A transfer with this description makes the test-only trigger below reject the ledger insert.
    private const string ForceRollbackMarker = "KAN-38 force rollback";

    private readonly ApiFactory _factory;
    private readonly HttpClient _client;

    public TransfersApiRollbackAndConcurrencyTests(PostgresFixture postgres)
    {
        _factory = new ApiFactory(postgres.ConnectionString);
        _client = _factory.CreateClient();
    }

    public async Task InitializeAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        await db.Database.MigrateAsync();

        // Exists only in this class's own container database, never in a migration.
        // It fires inside the transfer's transaction, after both balance updates are sent,
        // so the API has to roll the debit and the credit back.
        await db.Database.ExecuteSqlRawAsync($"""
            CREATE OR REPLACE FUNCTION kan38_fail_marked_transfer() RETURNS trigger AS $$
            BEGIN
                IF NEW."Description" = '{ForceRollbackMarker}' THEN
                    RAISE EXCEPTION 'KAN-38: forced failure while writing the ledger row';
                END IF;
                RETURN NEW;
            END;
            $$ LANGUAGE plpgsql;

            DROP TRIGGER IF EXISTS kan38_fail_marked_transfer ON "Transactions";

            CREATE TRIGGER kan38_fail_marked_transfer
                BEFORE INSERT ON "Transactions"
                FOR EACH ROW EXECUTE FUNCTION kan38_fail_marked_transfer();
            """);
    }

    public Task DisposeAsync()
    {
        _client.Dispose();
        _factory.Dispose();
        return Task.CompletedTask;
    }

    [Fact]
    public async Task PostTransfer_DatabaseFailsMidTransfer_Returns500AndRollsBackBothBalances()
    {
        var sender = await CreateUserAsync();
        var recipient = await CreateUserAsync();
        var from = await CreateAccountAsync(sender, 500.00m);
        var to = await CreateAccountAsync(recipient, 100.00m);
        var token = await CreateTokenAsync(sender);

        var response = await PostTransferAsync(token, from.Id, to.Iban, 200.00m, ForceRollbackMarker);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal(500.00m, await ReadBalanceAsync(from.Id));
        Assert.Equal(100.00m, await ReadBalanceAsync(to.Id));
        Assert.Equal(0, await CountLedgerRowsAsync(from.Id, to.Id));
    }

    [Fact]
    public async Task PostTransfer_AfterARolledBackTransfer_NextTransferSucceeds()
    {
        var sender = await CreateUserAsync();
        var recipient = await CreateUserAsync();
        var from = await CreateAccountAsync(sender, 300.00m);
        var to = await CreateAccountAsync(recipient, 0.00m);
        var token = await CreateTokenAsync(sender);

        var failed = await PostTransferAsync(token, from.Id, to.Iban, 100.00m, ForceRollbackMarker);
        Assert.Equal(HttpStatusCode.InternalServerError, failed.StatusCode);

        // the rolled-back transfer must not leave the rows locked or the money spent
        var succeeded = await PostTransferAsync(token, from.Id, to.Iban, 300.00m, "Μετά το rollback");

        Assert.Equal(HttpStatusCode.Created, succeeded.StatusCode);
        Assert.Equal(0.00m, await ReadBalanceAsync(from.Id));
        Assert.Equal(300.00m, await ReadBalanceAsync(to.Id));
        Assert.Equal(1, await CountLedgerRowsAsync(from.Id, to.Id));
    }

    [Fact]
    public async Task ParallelPosts_FromOneAccount_NeverSpendMoreThanTheBalance()
    {
        var sender = await CreateUserAsync();
        var recipient = await CreateUserAsync();
        var from = await CreateAccountAsync(sender, 100.00m);
        var to = await CreateAccountAsync(recipient, 0.00m);
        var token = await CreateTokenAsync(sender);

        // ten requests of 30 against 100: exactly three fit
        var responses = await PostAtOnceAsync(Enumerable.Range(0, 10)
            .Select(_ => (token, from.Id, to.Iban, 30.00m)));

        Assert.Equal(3, responses.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.Equal(7, responses.Count(r => r.StatusCode == HttpStatusCode.UnprocessableEntity));

        Assert.Equal(10.00m, await ReadBalanceAsync(from.Id));
        Assert.Equal(90.00m, await ReadBalanceAsync(to.Id));
        Assert.Equal(3, await CountLedgerRowsAsync(from.Id, to.Id));
    }

    [Fact]
    public async Task ParallelPosts_DrainingTheExactBalance_LeaveZeroNotNegative()
    {
        var sender = await CreateUserAsync();
        var recipient = await CreateUserAsync();
        var from = await CreateAccountAsync(sender, 50.00m);
        var to = await CreateAccountAsync(recipient, 0.00m);
        var token = await CreateTokenAsync(sender);

        // five requests for the whole balance at once: only one may win
        var responses = await PostAtOnceAsync(Enumerable.Range(0, 5)
            .Select(_ => (token, from.Id, to.Iban, 50.00m)));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);
        Assert.Equal(4, responses.Count(r => r.StatusCode == HttpStatusCode.UnprocessableEntity));

        Assert.Equal(0.00m, await ReadBalanceAsync(from.Id));
        Assert.Equal(50.00m, await ReadBalanceAsync(to.Id));
        Assert.Equal(1, await CountLedgerRowsAsync(from.Id, to.Id));
    }

    [Fact]
    public async Task ParallelPosts_InOppositeDirections_DoNotDeadlockAndKeepTheTotal()
    {
        var alice = await CreateUserAsync();
        var bob = await CreateUserAsync();
        var aliceAccount = await CreateAccountAsync(alice, 1000.00m);
        var bobAccount = await CreateAccountAsync(bob, 1000.00m);
        var aliceToken = await CreateTokenAsync(alice);
        var bobToken = await CreateTokenAsync(bob);

        // A→B and B→A interleaved; without ordered locking these would deadlock
        var requests = Enumerable.Range(0, 20)
            .Select(i => i % 2 == 0
                ? (aliceToken, aliceAccount.Id, bobAccount.Iban, 10.00m)
                : (bobToken, bobAccount.Id, aliceAccount.Iban, 10.00m));

        var responses = await PostAtOnceAsync(requests);

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.Created, r.StatusCode));

        Assert.Equal(1000.00m, await ReadBalanceAsync(aliceAccount.Id));
        Assert.Equal(1000.00m, await ReadBalanceAsync(bobAccount.Id));
        Assert.Equal(20, await CountLedgerRowsAsync(aliceAccount.Id, bobAccount.Id)
                         + await CountLedgerRowsAsync(bobAccount.Id, aliceAccount.Id));
    }

    // Starts every request together, so they reach the database at about the same moment.
    // Each HTTP request gets its own DI scope, DbContext and connection inside the API.
    private async Task<HttpResponseMessage[]> PostAtOnceAsync(
        IEnumerable<(string Token, int FromId, string ToIban, decimal Amount)> requests)
    {
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var tasks = requests
            .Select(r => Task.Run(async () =>
            {
                await start.Task;
                return await PostTransferAsync(r.Token, r.FromId, r.ToIban, r.Amount, "Ταυτόχρονη μεταφορά");
            }))
            .ToArray();

        start.SetResult();

        return await Task.WhenAll(tasks).WaitAsync(TimeSpan.FromSeconds(30));
    }

    private async Task<HttpResponseMessage> PostTransferAsync(
        string token,
        int fromId,
        string toIban,
        decimal amount,
        string description)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/transfers")
        {
            Content = JsonContent.Create(new TransferRequest
            {
                FromAccountId = fromId,
                ToIban = toIban,
                Amount = amount,
                Description = description
            })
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

    private async Task<User> CreateUserAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var user = new User
        {
            Username = $"kan38-{Guid.NewGuid():N}",
            PasswordHash = "not-used",
            Role = Role.Customer
        };

        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user;
    }

    private async Task<Account> CreateAccountAsync(User owner, decimal balance)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var account = new Account
        {
            UserId = owner.Id,
            Iban = $"GR{Guid.NewGuid():N}".ToUpperInvariant(),
            Balance = balance,
            Currency = "EUR"
        };

        db.Accounts.Add(account);
        await db.SaveChangesAsync();
        return account;
    }

    private async Task<decimal> ReadBalanceAsync(int accountId)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return (await db.Accounts.AsNoTracking().SingleAsync(a => a.Id == accountId)).Balance;
    }

    private async Task<int> CountLedgerRowsAsync(int fromId, int toId)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Transactions.CountAsync(t => t.FromAccountId == fromId && t.ToAccountId == toId);
    }
}
