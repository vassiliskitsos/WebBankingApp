using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using WebBanking.Api.Data;
using WebBanking.Api.Data.Entities;
using WebBanking.Api.Services.Interfaces;
using WebBanking.Tests.Infrastructure;

namespace WebBanking.Tests.Tests;

// KAN-35: debit, credit and ledger row are written in one database transaction.
// Uses the services registered in Program.cs against a real PostgreSQL container.
public sealed class UnitOfWorkTests
    : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    private readonly ApiFactory _factory;

    public UnitOfWorkTests(PostgresFixture postgres)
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
    public async Task Commit_PersistsDebitCreditAndLedgerRowTogether()
    {
        var (fromId, toId) = await CreateTwoAccountsAsync(fromBalance: 100m, toBalance: 20m);

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

            await unitOfWork.BeginAsync();
            await StageTransferAsync(scope, fromId, toId, 30m);
            await unitOfWork.CommitAsync();
        }

        var (fromBalance, toBalance) = await ReadBalancesAsync(fromId, toId);
        Assert.Equal(70m, fromBalance);
        Assert.Equal(50m, toBalance);

        var ledger = await ReadLedgerAsync(fromId);
        var row = Assert.Single(ledger);
        Assert.Equal(toId, row.ToAccountId);
        Assert.Equal(30m, row.Amount);
    }

    [Fact]
    public async Task Rollback_DiscardsEverythingAndClearsStagedChanges()
    {
        var (fromId, toId) = await CreateTwoAccountsAsync(fromBalance: 100m, toBalance: 20m);

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            await unitOfWork.BeginAsync();
            await StageTransferAsync(scope, fromId, toId, 30m);
            await db.SaveChangesAsync(); // written inside the open transaction

            await unitOfWork.RollbackAsync();

            Assert.Empty(db.ChangeTracker.Entries());
        }

        var (fromBalance, toBalance) = await ReadBalancesAsync(fromId, toId);
        Assert.Equal(100m, fromBalance);
        Assert.Equal(20m, toBalance);
        Assert.Empty(await ReadLedgerAsync(fromId));
    }

    [Fact]
    public async Task FailedLedgerInsert_LeavesBalancesUnchanged()
    {
        var (fromId, toId) = await CreateTwoAccountsAsync(fromBalance: 100m, toBalance: 20m);

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

            await unitOfWork.BeginAsync();
            try
            {
                // The balance updates are valid, the ledger row breaks CK_Transactions_Amount_Positive.
                await StageTransferAsync(scope, fromId, toId, 30m, ledgerAmount: -30m);

                await Assert.ThrowsAsync<DbUpdateException>(() => unitOfWork.CommitAsync());
            }
            finally
            {
                await unitOfWork.RollbackAsync();
            }
        }

        var (fromBalance, toBalance) = await ReadBalancesAsync(fromId, toId);
        Assert.Equal(100m, fromBalance);
        Assert.Equal(20m, toBalance);
        Assert.Empty(await ReadLedgerAsync(fromId));
    }

    [Fact]
    public async Task TransactionRepositoryAdd_WritesNothingUntilCommit()
    {
        var (fromId, toId) = await CreateTwoAccountsAsync(fromBalance: 100m, toBalance: 0m);

        await using var scope = _factory.Services.CreateAsyncScope();
        var transactions = scope.ServiceProvider.GetRequiredService<ITransactionRepository>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        transactions.Add(NewTransaction(fromId, toId, 5m));

        Assert.Empty(await ReadLedgerAsync(fromId));

        await unitOfWork.CommitAsync();

        Assert.Single(await ReadLedgerAsync(fromId));
    }

    [Fact]
    public async Task BeginTwice_Throws()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        await unitOfWork.BeginAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() => unitOfWork.BeginAsync());

        await unitOfWork.RollbackAsync();
    }

    [Fact]
    public async Task RollbackTwice_And_RollbackWithoutBegin_AreNoOps()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        await unitOfWork.RollbackAsync();

        await unitOfWork.BeginAsync();
        await unitOfWork.RollbackAsync();
        await unitOfWork.RollbackAsync();

        // A new transaction can start after the previous one ended.
        await unitOfWork.BeginAsync();
        await unitOfWork.RollbackAsync();
    }

    // Debits the source, credits the destination and adds the ledger row, without saving.
    private static async Task StageTransferAsync(
        AsyncServiceScope scope,
        int fromId,
        int toId,
        decimal amount,
        decimal? ledgerAmount = null)
    {
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var transactions = scope.ServiceProvider.GetRequiredService<ITransactionRepository>();

        var from = await db.Accounts.SingleAsync(a => a.Id == fromId);
        var to = await db.Accounts.SingleAsync(a => a.Id == toId);

        from.Balance -= amount;
        to.Balance += amount;

        transactions.Add(NewTransaction(fromId, toId, ledgerAmount ?? amount));
    }

    private async Task<(int From, int To)> CreateTwoAccountsAsync(decimal fromBalance, decimal toBalance)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var user = new User
        {
            Username = $"uow-{Guid.NewGuid():N}",
            PasswordHash = "not-used",
            Role = Role.Customer
        };
        var from = new Account { Iban = $"GR{Guid.NewGuid():N}", Balance = fromBalance, Currency = "EUR" };
        var to = new Account { Iban = $"GR{Guid.NewGuid():N}", Balance = toBalance, Currency = "EUR" };
        user.Accounts.Add(from);
        user.Accounts.Add(to);

        db.Users.Add(user);
        await db.SaveChangesAsync();

        return (from.Id, to.Id);
    }

    private async Task<(decimal From, decimal To)> ReadBalancesAsync(int fromId, int toId)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var from = await db.Accounts.AsNoTracking().SingleAsync(a => a.Id == fromId);
        var to = await db.Accounts.AsNoTracking().SingleAsync(a => a.Id == toId);

        return (from.Balance, to.Balance);
    }

    private async Task<List<Transaction>> ReadLedgerAsync(int fromId)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        return await db.Transactions
            .AsNoTracking()
            .Where(t => t.FromAccountId == fromId)
            .ToListAsync();
    }

    private static Transaction NewTransaction(int fromId, int toId, decimal amount) => new()
    {
        FromAccountId = fromId,
        ToAccountId = toId,
        Amount = amount,
        CreatedAt = DateTime.UtcNow,
        Description = "Δοκιμή"
    };
}
