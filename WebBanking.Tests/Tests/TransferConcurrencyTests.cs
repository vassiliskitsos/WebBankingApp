using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using WebBanking.Api.Data;
using WebBanking.Api.Data.Entities;
using WebBanking.Api.Services.Interfaces;
using WebBanking.Contracts.Common;
using WebBanking.Contracts.Transfers;
using WebBanking.Tests.Infrastructure;

namespace WebBanking.Tests.Tests;

// KAN-36: transfers running at the same time against a real PostgreSQL container.
// Each transfer gets its own DI scope, so its own DbContext and connection, like two HTTP requests.
public sealed class TransferConcurrencyTests
    : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    private readonly ApiFactory _factory;

    public TransferConcurrencyTests(PostgresFixture postgres)
    {
        _factory = new ApiFactory(postgres.ConnectionString);
    }

    public async Task InitializeAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.MigrateAsync();
    }

    public Task DisposeAsync()
    {
        _factory.Dispose();
        return Task.CompletedTask;
    }

    [Fact]
    public async Task ParallelTransfersFromOneAccount_NeverSpendMoreThanTheBalance()
    {
        var sender = await CreateUserAsync();
        var recipient = await CreateUserAsync();
        var from = await CreateAccountAsync(sender, 100.00m);
        var to = await CreateAccountAsync(recipient, 0.00m);

        // ten requests of 30 against 100: only three fit
        var results = await RunAtOnceAsync(Enumerable.Range(0, 10)
            .Select(_ => (sender, from.Id, to.Iban, 30.00m)));

        Assert.Equal(3, results.Count(r => r.IsSuccess));
        Assert.All(
            results.Where(r => !r.IsSuccess),
            r => Assert.Equal(ErrorType.Unprocessable, r.Error!.Type));

        Assert.Equal(10.00m, await ReadBalanceAsync(from.Id));
        Assert.Equal(90.00m, await ReadBalanceAsync(to.Id));
        Assert.Equal(3, await CountLedgerRowsAsync(from.Id, to.Id));
    }

    [Fact]
    public async Task OppositeTransfersBetweenTwoAccounts_DoNotDeadlockAndKeepTheTotal()
    {
        var alice = await CreateUserAsync();
        var bob = await CreateUserAsync();
        var a = await CreateAccountAsync(alice, 1_000.00m);
        var b = await CreateAccountAsync(bob, 1_000.00m);

        // A→B and B→A interleaved: locking in request order would deadlock here
        var requests = Enumerable.Range(0, 20)
            .Select(i => i % 2 == 0
                ? (alice, a.Id, b.Iban, 10.00m)
                : (bob, b.Id, a.Iban, 15.00m));

        var results = await RunAtOnceAsync(requests);

        Assert.All(results, r => Assert.True(r.IsSuccess, r.Error?.Message));
        Assert.Equal(1_050.00m, await ReadBalanceAsync(a.Id));
        Assert.Equal(950.00m, await ReadBalanceAsync(b.Id));
        Assert.Equal(10, await CountLedgerRowsAsync(a.Id, b.Id));
        Assert.Equal(10, await CountLedgerRowsAsync(b.Id, a.Id));
    }

    [Fact]
    public async Task ParallelTransfersIntoOneAccount_LoseNoCredit()
    {
        var recipient = await CreateUserAsync();
        var to = await CreateAccountAsync(recipient, 0.00m);

        var requests = new List<(User, int, string, decimal)>();
        for (var i = 0; i < 10; i++)
        {
            var sender = await CreateUserAsync();
            var from = await CreateAccountAsync(sender, 50.00m);
            requests.Add((sender, from.Id, to.Iban, 12.34m));
        }

        var results = await RunAtOnceAsync(requests);

        Assert.All(results, r => Assert.True(r.IsSuccess, r.Error?.Message));
        Assert.Equal(123.40m, await ReadBalanceAsync(to.Id));
    }

    [Fact]
    public async Task Transfer_WaitsForTheRowLock_AndRechecksTheBalanceInsideTheTransaction()
    {
        var sender = await CreateUserAsync();
        var recipient = await CreateUserAsync();
        var from = await CreateAccountAsync(sender, 100.00m);
        var to = await CreateAccountAsync(recipient, 0.00m);

        // another session locks the source row and empties it, but has not committed yet
        await using var blockerScope = _factory.Services.CreateAsyncScope();
        var blockerDb = blockerScope.ServiceProvider.GetRequiredService<AppDbContext>();
        await using var blocker = await blockerDb.Database.BeginTransactionAsync();
        await blockerDb.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT 1 FROM \"Accounts\" WHERE \"Id\" = {from.Id} FOR UPDATE");
        await blockerDb.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE \"Accounts\" SET \"Balance\" = 0 WHERE \"Id\" = {from.Id}");

        // the pre-checks outside the transaction still see 100
        var transfer = TransferAsync(sender, from.Id, to.Iban, 60.00m);

        await Task.Delay(TimeSpan.FromMilliseconds(500));
        Assert.False(transfer.IsCompleted, "the transfer should be waiting on the row lock");

        await blocker.CommitAsync();

        var result = await transfer.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.False(result.IsSuccess);
        Assert.Equal(ErrorType.Unprocessable, result.Error!.Type);
        Assert.Equal(0.00m, await ReadBalanceAsync(from.Id));
        Assert.Equal(0.00m, await ReadBalanceAsync(to.Id));
        Assert.Equal(0, await CountLedgerRowsAsync(from.Id, to.Id));
    }

    // Starts every transfer together, so they reach the database at about the same moment.
    private async Task<Result<TransactionDto>[]> RunAtOnceAsync(
        IEnumerable<(User User, int FromId, string ToIban, decimal Amount)> requests)
    {
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var tasks = requests
            .Select(r => Task.Run(async () =>
            {
                await start.Task;
                return await TransferAsync(r.User, r.FromId, r.ToIban, r.Amount);
            }))
            .ToArray();

        start.SetResult();

        return await Task.WhenAll(tasks).WaitAsync(TimeSpan.FromSeconds(30));
    }

    private async Task<Result<TransactionDto>> TransferAsync(
        User user,
        int fromId,
        string toIban,
        decimal amount)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<ITransferService>();

        return await service.TransferAsync(user.Id, new TransferRequest
        {
            FromAccountId = fromId,
            ToIban = toIban,
            Amount = amount,
            Description = "Ταυτόχρονη μεταφορά"
        });
    }

    private async Task<User> CreateUserAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var user = new User
        {
            Username = $"concurrency-{Guid.NewGuid():N}",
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

        return await db.Accounts
            .AsNoTracking()
            .Where(a => a.Id == accountId)
            .Select(a => a.Balance)
            .SingleAsync();
    }

    private async Task<int> CountLedgerRowsAsync(int fromId, int toId)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        return await db.Transactions
            .AsNoTracking()
            .CountAsync(t => t.FromAccountId == fromId && t.ToAccountId == toId);
    }
}
