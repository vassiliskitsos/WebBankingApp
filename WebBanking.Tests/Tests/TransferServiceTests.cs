using Microsoft.EntityFrameworkCore;
using WebBanking.Api.Data;
using WebBanking.Api.Data.Entities;
using WebBanking.Api.Data.Repositories;
using WebBanking.Api.Services;
using WebBanking.Api.Services.Interfaces;
using WebBanking.Contracts.Common;
using WebBanking.Contracts.Transfers;
using WebBanking.Tests.Infrastructure;

namespace WebBanking.Tests.Tests;

public sealed class TransferServiceTests
{
    [Fact]
    public async Task TransferAsync_ValidTransfer_DebitsSourceCreditsDestinationAndPersistsTransaction()
    {
        var source = new Account { Id = 10, UserId = 1, Iban = "GR1000000000000000000000001", Balance = 500.00m, Currency = "EUR" };
        var destination = new Account { Id = 20, UserId = 2, Iban = "GR2000000000000000000000002", Balance = 120.50m, Currency = "EUR" };

        var repo = new InMemoryAccountRepository(source, destination);
        var txRepo = new InMemoryTransactionRepository();
        var uow = new RecordingUnitOfWork();
        var service = new TransferService(repo, txRepo, uow);

        var result = await service.TransferAsync(
            userId: 1,
            new TransferRequest
            {
                FromAccountId = 10,
                ToIban = "GR2000000000000000000000002",
                Amount = 150.25m,
                Description = "  Rent payment  "
            });

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        Assert.Equal(349.75m, source.Balance);
        Assert.Equal(270.75m, destination.Balance);

        Assert.Equal(10, result.Value.FromAccountId);
        Assert.Equal(source.Iban, result.Value.FromIban);
        Assert.Equal(20, result.Value.ToAccountId);
        Assert.Equal(destination.Iban, result.Value.ToIban);
        Assert.Equal(150.25m, result.Value.Amount);
        Assert.Equal("Rent payment", result.Value.Description);

        var recordedTx = Assert.Single(txRepo.Added);
        Assert.Equal(10, recordedTx.FromAccountId);
        Assert.Equal(20, recordedTx.ToAccountId);
        Assert.Equal(150.25m, recordedTx.Amount);
        Assert.Equal("Rent payment", recordedTx.Description);

        Assert.Equal(1, uow.BeginCount);
        Assert.Equal(1, uow.CommitCount);
        Assert.Equal(0, uow.RollbackCount);
    }

    [Fact]
    public async Task TransferAsync_LocksAccountsInAscendingIdOrder_ToPreventDeadlocks()
    {
        // Source Id (50) > Destination Id (5): lock order must still be 5 first, then 50.
        var source = new Account { Id = 50, UserId = 1, Iban = "GR5000000000000000000000050", Balance = 300m, Currency = "EUR" };
        var destination = new Account { Id = 5, UserId = 2, Iban = "GR0500000000000000000000005", Balance = 100m, Currency = "EUR" };

        var repo = new InMemoryAccountRepository(source, destination);
        var txRepo = new InMemoryTransactionRepository();
        var uow = new RecordingUnitOfWork();
        var service = new TransferService(repo, txRepo, uow);

        var result = await service.TransferAsync(
            userId: 1,
            new TransferRequest
            {
                FromAccountId = 50,
                ToIban = destination.Iban,
                Amount = 50m,
                Description = "Order test"
            });

        Assert.True(result.IsSuccess);
        Assert.Equal([5, 50], repo.LockedIdsOrder);
    }

    [Fact]
    public async Task TransferAsync_SourceNotOwnedByCaller_ReturnsNotFoundWithoutRevealingExistence()
    {
        var othersAccount = new Account { Id = 10, UserId = 999, Iban = "GR1000000000000000000000001", Balance = 1000m, Currency = "EUR" };
        var destination = new Account { Id = 20, UserId = 1, Iban = "GR2000000000000000000000002", Balance = 100m, Currency = "EUR" };

        var repo = new InMemoryAccountRepository(othersAccount, destination);
        var txRepo = new InMemoryTransactionRepository();
        var uow = new RecordingUnitOfWork();
        var service = new TransferService(repo, txRepo, uow);

        var result = await service.TransferAsync(
            userId: 1,
            new TransferRequest
            {
                FromAccountId = 10,
                ToIban = destination.Iban,
                Amount = 50m
            });

        Assert.False(result.IsSuccess);
        Assert.NotNull(result.Error);
        Assert.Equal(ErrorType.NotFound, result.Error.Type);
        Assert.Equal(1000m, othersAccount.Balance);
        Assert.Equal(100m, destination.Balance);
        Assert.Empty(txRepo.Added);
        Assert.Equal(0, uow.BeginCount);
    }

    [Fact]
    public async Task TransferAsync_NonExistentSourceAccount_ReturnsNotFound()
    {
        var destination = new Account { Id = 20, UserId = 2, Iban = "GR2000000000000000000000002", Balance = 100m, Currency = "EUR" };

        var repo = new InMemoryAccountRepository(destination);
        var txRepo = new InMemoryTransactionRepository();
        var uow = new RecordingUnitOfWork();
        var service = new TransferService(repo, txRepo, uow);

        var result = await service.TransferAsync(
            userId: 1,
            new TransferRequest
            {
                FromAccountId = 999,
                ToIban = destination.Iban,
                Amount = 25m
            });

        Assert.False(result.IsSuccess);
        Assert.Equal(ErrorType.NotFound, result.Error!.Type);
    }

    [Fact]
    public async Task TransferAsync_NonExistentDestinationIban_ReturnsNotFound()
    {
        var source = new Account { Id = 10, UserId = 1, Iban = "GR1000000000000000000000001", Balance = 500m, Currency = "EUR" };

        var repo = new InMemoryAccountRepository(source);
        var txRepo = new InMemoryTransactionRepository();
        var uow = new RecordingUnitOfWork();
        var service = new TransferService(repo, txRepo, uow);

        var result = await service.TransferAsync(
            userId: 1,
            new TransferRequest
            {
                FromAccountId = 10,
                ToIban = "GR9999999999999999999999999",
                Amount = 50m
            });

        Assert.False(result.IsSuccess);
        Assert.Equal(ErrorType.NotFound, result.Error!.Type);
        Assert.Equal(500m, source.Balance);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public async Task TransferAsync_InvalidFromAccountId_ReturnsValidationError(int invalidAccountId)
    {
        var repo = new InMemoryAccountRepository();
        var txRepo = new InMemoryTransactionRepository();
        var uow = new RecordingUnitOfWork();
        var service = new TransferService(repo, txRepo, uow);

        var result = await service.TransferAsync(
            userId: 1,
            new TransferRequest
            {
                FromAccountId = invalidAccountId,
                ToIban = "GR2000000000000000000000002",
                Amount = 50m
            });

        Assert.False(result.IsSuccess);
        Assert.Equal(ErrorType.Validation, result.Error!.Type);
        Assert.Equal(0, uow.BeginCount);
    }

    [Fact]
    public async Task TransferAsync_NullRequest_ThrowsArgumentNullException()
    {
        var repo = new InMemoryAccountRepository();
        var txRepo = new InMemoryTransactionRepository();
        var uow = new RecordingUnitOfWork();
        var service = new TransferService(repo, txRepo, uow);

        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            service.TransferAsync(userId: 1, request: null!));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-0.01)]
    [InlineData(-100)]
    public async Task TransferAsync_NonPositiveAmount_ReturnsValidationError(decimal invalidAmount)
    {
        var source = new Account { Id = 10, UserId = 1, Iban = "GR1000000000000000000000001", Balance = 500m, Currency = "EUR" };
        var destination = new Account { Id = 20, UserId = 2, Iban = "GR2000000000000000000000002", Balance = 100m, Currency = "EUR" };

        var repo = new InMemoryAccountRepository(source, destination);
        var txRepo = new InMemoryTransactionRepository();
        var uow = new RecordingUnitOfWork();
        var service = new TransferService(repo, txRepo, uow);

        var result = await service.TransferAsync(
            userId: 1,
            new TransferRequest
            {
                FromAccountId = 10,
                ToIban = destination.Iban,
                Amount = invalidAmount
            });

        Assert.False(result.IsSuccess);
        Assert.Equal(ErrorType.Validation, result.Error!.Type);
        Assert.Equal(500m, source.Balance);
        Assert.Equal(0, uow.BeginCount);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task TransferAsync_BlankDestinationIban_ReturnsValidationError(string blankIban)
    {
        var source = new Account { Id = 10, UserId = 1, Iban = "GR1000000000000000000000001", Balance = 500m, Currency = "EUR" };

        var repo = new InMemoryAccountRepository(source);
        var txRepo = new InMemoryTransactionRepository();
        var uow = new RecordingUnitOfWork();
        var service = new TransferService(repo, txRepo, uow);

        var result = await service.TransferAsync(
            userId: 1,
            new TransferRequest
            {
                FromAccountId = 10,
                ToIban = blankIban,
                Amount = 50m
            });

        Assert.False(result.IsSuccess);
        Assert.Equal(ErrorType.Validation, result.Error!.Type);
    }

    [Fact]
    public async Task TransferAsync_SameSourceAndDestinationAccount_ReturnsValidationError()
    {
        var account = new Account { Id = 10, UserId = 1, Iban = "GR1000000000000000000000001", Balance = 500m, Currency = "EUR" };

        var repo = new InMemoryAccountRepository(account);
        var txRepo = new InMemoryTransactionRepository();
        var uow = new RecordingUnitOfWork();
        var service = new TransferService(repo, txRepo, uow);

        var result = await service.TransferAsync(
            userId: 1,
            new TransferRequest
            {
                FromAccountId = 10,
                ToIban = account.Iban,
                Amount = 50m
            });

        Assert.False(result.IsSuccess);
        Assert.Equal(ErrorType.Validation, result.Error!.Type);
        Assert.Equal(500m, account.Balance);
        Assert.Empty(txRepo.Added);
    }

    [Fact]
    public async Task TransferAsync_DifferentCurrencies_ReturnsValidationError()
    {
        var eurAccount = new Account { Id = 10, UserId = 1, Iban = "GR1000000000000000000000001", Balance = 500m, Currency = "EUR" };
        var usdAccount = new Account { Id = 20, UserId = 2, Iban = "US2000000000000000000000002", Balance = 100m, Currency = "USD" };

        var repo = new InMemoryAccountRepository(eurAccount, usdAccount);
        var txRepo = new InMemoryTransactionRepository();
        var uow = new RecordingUnitOfWork();
        var service = new TransferService(repo, txRepo, uow);

        var result = await service.TransferAsync(
            userId: 1,
            new TransferRequest
            {
                FromAccountId = 10,
                ToIban = usdAccount.Iban,
                Amount = 50m
            });

        Assert.False(result.IsSuccess);
        Assert.Equal(ErrorType.Validation, result.Error!.Type);
        Assert.Equal(500m, eurAccount.Balance);
        Assert.Equal(100m, usdAccount.Balance);
        Assert.Empty(txRepo.Added);
    }

    [Fact]
    public async Task TransferAsync_InsufficientBalance_RollsBackAndReturnsUnprocessable()
    {
        var source = new Account { Id = 10, UserId = 1, Iban = "GR1000000000000000000000001", Balance = 99.99m, Currency = "EUR" };
        var destination = new Account { Id = 20, UserId = 2, Iban = "GR2000000000000000000000002", Balance = 100m, Currency = "EUR" };

        var repo = new InMemoryAccountRepository(source, destination);
        var txRepo = new InMemoryTransactionRepository();
        var uow = new RecordingUnitOfWork();
        var service = new TransferService(repo, txRepo, uow);

        var result = await service.TransferAsync(
            userId: 1,
            new TransferRequest
            {
                FromAccountId = 10,
                ToIban = destination.Iban,
                Amount = 100.00m
            });

        Assert.False(result.IsSuccess);
        Assert.Equal(ErrorType.Unprocessable, result.Error!.Type);
        Assert.Equal(99.99m, source.Balance);
        Assert.Equal(100m, destination.Balance);
        Assert.Empty(txRepo.Added);
        Assert.Equal(1, uow.BeginCount);
        Assert.Equal(1, uow.RollbackCount);
        Assert.Equal(0, uow.CommitCount);
    }

    [Fact]
    public async Task TransferAsync_ExactBalance_SucceedsAndLeavesZeroBalance()
    {
        var source = new Account { Id = 10, UserId = 1, Iban = "GR1000000000000000000000001", Balance = 250.00m, Currency = "EUR" };
        var destination = new Account { Id = 20, UserId = 2, Iban = "GR2000000000000000000000002", Balance = 10.00m, Currency = "EUR" };

        var repo = new InMemoryAccountRepository(source, destination);
        var txRepo = new InMemoryTransactionRepository();
        var uow = new RecordingUnitOfWork();
        var service = new TransferService(repo, txRepo, uow);

        var result = await service.TransferAsync(
            userId: 1,
            new TransferRequest
            {
                FromAccountId = 10,
                ToIban = destination.Iban,
                Amount = 250.00m
            });

        Assert.True(result.IsSuccess);
        Assert.Equal(0.00m, source.Balance);
        Assert.Equal(260.00m, destination.Balance);
        Assert.Equal(1, uow.CommitCount);
    }

    [Fact]
    public async Task TransferAsync_CommitThrowsException_RollsBackAndRethrows()
    {
        var source = new Account { Id = 10, UserId = 1, Iban = "GR1000000000000000000000001", Balance = 500m, Currency = "EUR" };
        var destination = new Account { Id = 20, UserId = 2, Iban = "GR2000000000000000000000002", Balance = 100m, Currency = "EUR" };

        var repo = new InMemoryAccountRepository(source, destination);
        var txRepo = new InMemoryTransactionRepository();
        var uow = new RecordingUnitOfWork { ThrowOnCommit = new InvalidOperationException("DB commit failure") };
        var service = new TransferService(repo, txRepo, uow);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.TransferAsync(
                userId: 1,
                new TransferRequest
                {
                    FromAccountId = 10,
                    ToIban = destination.Iban,
                    Amount = 50m
                }));

        Assert.Equal(1, uow.BeginCount);
        Assert.Equal(0, uow.CommitCount);
        Assert.Equal(1, uow.RollbackCount);
    }

    private sealed class InMemoryAccountRepository(params Account[] seedAccounts) : IAccountRepository
    {
        private readonly List<Account> _accounts = [.. seedAccounts];

        public List<int> LockedIdsOrder { get; } = [];

        public Task<IReadOnlyList<Account>> GetByUserIdAsync(
            int userId,
            CancellationToken cancellationToken = default)
        {
            IReadOnlyList<Account> matches = _accounts.Where(a => a.UserId == userId).ToList();
            return Task.FromResult(matches);
        }

        public Task<Account?> GetOwnedAsync(
            int accountId,
            int userId,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(_accounts.FirstOrDefault(a => a.Id == accountId && a.UserId == userId));
        }

        public Task<Account?> GetByIbanAsync(
            string iban,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(_accounts.FirstOrDefault(
                a => string.Equals(a.Iban, iban.Trim(), StringComparison.OrdinalIgnoreCase)));
        }

        public Task<Account?> GetForUpdateAsync(
            int accountId,
            CancellationToken cancellationToken = default)
        {
            LockedIdsOrder.Add(accountId);
            return Task.FromResult(_accounts.FirstOrDefault(a => a.Id == accountId));
        }

        public void Update(Account account)
        {
            // Entities are mutated in-memory.
        }
    }

    private sealed class InMemoryTransactionRepository : ITransactionRepository
    {
        private int _nextId = 1;

        public List<Transaction> Added { get; } = [];

        public void Add(Transaction transaction)
        {
            transaction.Id = _nextId++;
            Added.Add(transaction);
        }
    }

    private sealed class RecordingUnitOfWork : IUnitOfWork
    {
        public Exception? ThrowOnCommit { get; init; }
        public int BeginCount { get; private set; }
        public int CommitCount { get; private set; }
        public int RollbackCount { get; private set; }

        public Task BeginAsync(CancellationToken cancellationToken = default)
        {
            BeginCount++;
            return Task.CompletedTask;
        }

        public Task CommitAsync(CancellationToken cancellationToken = default)
        {
            if (ThrowOnCommit is not null)
            {
                throw ThrowOnCommit;
            }

            CommitCount++;
            return Task.CompletedTask;
        }

        public Task RollbackAsync(CancellationToken cancellationToken = default)
        {
            RollbackCount++;
            return Task.CompletedTask;
        }
    }
}

public sealed class TransferServicePostgresIntegrationTests
    : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    private readonly PostgresFixture _postgres;

    public TransferServicePostgresIntegrationTests(PostgresFixture postgres)
    {
        _postgres = postgres;
    }

    public async Task InitializeAsync()
    {
        await using var db = CreateContext();
        await db.Database.MigrateAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task TransferAsync_AgainstRealPostgres_UpdatesAccountBalancesAndPersistsTransaction()
    {
        int senderId;
        int sourceAccountId;
        string destinationIban;
        int destinationAccountId;

        await using (var seedDb = CreateContext())
        {
            var sender = new User { Username = $"sender-{Guid.NewGuid():N}", PasswordHash = "hash", Role = Role.Customer };
            var receiver = new User { Username = $"receiver-{Guid.NewGuid():N}", PasswordHash = "hash", Role = Role.Customer };
            seedDb.Users.AddRange(sender, receiver);
            await seedDb.SaveChangesAsync();

            var source = new Account
            {
                UserId = sender.Id,
                Iban = $"GR{Guid.NewGuid():N}"[..27].ToUpperInvariant(),
                Balance = 400.00m,
                Currency = "EUR"
            };
            var destination = new Account
            {
                UserId = receiver.Id,
                Iban = $"GR{Guid.NewGuid():N}"[..27].ToUpperInvariant(),
                Balance = 50.00m,
                Currency = "EUR"
            };
            seedDb.Accounts.AddRange(source, destination);
            await seedDb.SaveChangesAsync();

            senderId = sender.Id;
            sourceAccountId = source.Id;
            destinationIban = destination.Iban;
            destinationAccountId = destination.Id;
        }

        await using var db = CreateContext();
        var accountRepo = new AccountRepository(db);
        var txRepo = new TransactionRepository(db);
        var uow = new UnitOfWork(db);
        var service = new TransferService(accountRepo, txRepo, uow);

        var result = await service.TransferAsync(
            senderId,
            new TransferRequest
            {
                FromAccountId = sourceAccountId,
                ToIban = destinationIban,
                Amount = 125.50m,
                Description = "Postgres transfer"
            });

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        Assert.Equal(125.50m, result.Value.Amount);

        await using var verifyDb = CreateContext();
        var updatedSource = await verifyDb.Accounts.SingleAsync(a => a.Id == sourceAccountId);
        var updatedDestination = await verifyDb.Accounts.SingleAsync(a => a.Id == destinationAccountId);
        var savedTransaction = await verifyDb.Transactions.SingleAsync(t => t.Id == result.Value.Id);

        Assert.Equal(274.50m, updatedSource.Balance);
        Assert.Equal(175.50m, updatedDestination.Balance);
        Assert.Equal(sourceAccountId, savedTransaction.FromAccountId);
        Assert.Equal(destinationAccountId, savedTransaction.ToAccountId);
        Assert.Equal(125.50m, savedTransaction.Amount);
        Assert.Equal("Postgres transfer", savedTransaction.Description);
    }

    [Fact]
    public async Task TransferAsync_AgainstRealPostgres_InsufficientBalance_RollsBackWithoutModifyingBalances()
    {
        int senderId;
        int sourceAccountId;
        string destinationIban;
        int destinationAccountId;

        await using (var seedDb = CreateContext())
        {
            var sender = new User { Username = $"sender-{Guid.NewGuid():N}", PasswordHash = "hash", Role = Role.Customer };
            var receiver = new User { Username = $"receiver-{Guid.NewGuid():N}", PasswordHash = "hash", Role = Role.Customer };
            seedDb.Users.AddRange(sender, receiver);
            await seedDb.SaveChangesAsync();

            var source = new Account
            {
                UserId = sender.Id,
                Iban = $"GR{Guid.NewGuid():N}"[..27].ToUpperInvariant(),
                Balance = 50.00m,
                Currency = "EUR"
            };
            var destination = new Account
            {
                UserId = receiver.Id,
                Iban = $"GR{Guid.NewGuid():N}"[..27].ToUpperInvariant(),
                Balance = 100.00m,
                Currency = "EUR"
            };
            seedDb.Accounts.AddRange(source, destination);
            await seedDb.SaveChangesAsync();

            senderId = sender.Id;
            sourceAccountId = source.Id;
            destinationIban = destination.Iban;
            destinationAccountId = destination.Id;
        }

        await using var db = CreateContext();
        var service = new TransferService(
            new AccountRepository(db),
            new TransactionRepository(db),
            new UnitOfWork(db));

        var result = await service.TransferAsync(
            senderId,
            new TransferRequest
            {
                FromAccountId = sourceAccountId,
                ToIban = destinationIban,
                Amount = 200.00m,
                Description = "Should rollback"
            });

        Assert.False(result.IsSuccess);
        Assert.Equal(ErrorType.Unprocessable, result.Error!.Type);

        await using var verifyDb = CreateContext();
        var unchangedSource = await verifyDb.Accounts.SingleAsync(a => a.Id == sourceAccountId);
        var unchangedDestination = await verifyDb.Accounts.SingleAsync(a => a.Id == destinationAccountId);
        var txExists = await verifyDb.Transactions.AnyAsync(t => t.FromAccountId == sourceAccountId);

        Assert.Equal(50.00m, unchangedSource.Balance);
        Assert.Equal(100.00m, unchangedDestination.Balance);
        Assert.False(txExists);
    }

    private AppDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(_postgres.ConnectionString)
            .Options);
}
