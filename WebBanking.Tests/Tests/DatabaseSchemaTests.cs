using Microsoft.EntityFrameworkCore;
using Npgsql;
using WebBanking.Api.Data;
using WebBanking.Api.Data.Entities;
using WebBanking.Tests.Infrastructure;

namespace WebBanking.Tests.Tests;

// Applies the real migrations to a clean PostgreSQL container and checks the constraints from KAN-25.
public sealed class DatabaseSchemaTests : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    private readonly PostgresFixture _postgres;

    public DatabaseSchemaTests(PostgresFixture postgres)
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
    public async Task Migrations_AreAllApplied()
    {
        await using var db = CreateContext();

        var pending = await db.Database.GetPendingMigrationsAsync();

        var applied = await db.Database.GetAppliedMigrationsAsync();

        Assert.Empty(pending);
        Assert.Contains(applied, m => m.EndsWith("_InitialCreate"));
        Assert.Contains(applied, m => m.EndsWith("_AddBeneficiaries"));
        Assert.Contains(applied, m => m.EndsWith("_AddTransactions"));
    }

    [Fact]
    public async Task Username_MustBeUnique()
    {
        await using var db = CreateContext();
        db.Users.Add(NewUser("duplicate-user"));
        await db.SaveChangesAsync();

        await using var other = CreateContext();
        other.Users.Add(NewUser("duplicate-user"));

        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => other.SaveChangesAsync());
        AssertUniqueViolation(ex, "IX_Users_Username");
    }

    [Fact]
    public async Task Iban_MustBeUnique()
    {
        await using var db = CreateContext();
        var user = NewUser("iban-owner");
        user.Accounts.Add(NewAccount("GR0000000000000000000000001"));
        db.Users.Add(user);
        await db.SaveChangesAsync();

        await using var other = CreateContext();
        var otherUser = NewUser("iban-copier");
        otherUser.Accounts.Add(NewAccount("GR0000000000000000000000001"));
        other.Users.Add(otherUser);

        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => other.SaveChangesAsync());
        AssertUniqueViolation(ex, "IX_Accounts_Iban");
    }

    [Fact]
    public async Task BeneficiaryIndexes_AreApplied()
    {
        await using var db = CreateContext();

        var userIdIndex = await GetIndexDefinitionAsync(db, "IX_Beneficiaries_UserId");
        var uniqueUserIbanIndex = await GetIndexDefinitionAsync(db, "IX_Beneficiaries_UserId_Iban");

        Assert.Contains("(\"UserId\")", userIdIndex);
        Assert.Contains("UNIQUE INDEX", uniqueUserIbanIndex);
        Assert.Contains("(\"UserId\", \"Iban\")", uniqueUserIbanIndex);
    }

    [Fact]
    public async Task BeneficiaryIban_MustBeUniquePerUser()
    {
        await using var db = CreateContext();
        var user = NewUser("beneficiary-duplicate-owner");
        user.Beneficiaries.Add(NewBeneficiary("GR0000000000000000000000004"));
        user.Beneficiaries.Add(NewBeneficiary("GR0000000000000000000000004"));
        db.Users.Add(user);

        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());

        AssertUniqueViolation(ex, "IX_Beneficiaries_UserId_Iban");
    }

    [Fact]
    public async Task UserWithBeneficiaries_CannotBeDeleted()
    {
        int userId;
        await using (var seed = CreateContext())
        {
            var user = NewUser("beneficiary-delete-owner");
            user.Beneficiaries.Add(NewBeneficiary("GR0000000000000000000000005"));
            seed.Users.Add(user);
            await seed.SaveChangesAsync();
            userId = user.Id;
        }

        await using var db = CreateContext();
        var userToDelete = await db.Users.SingleAsync(u => u.Id == userId);
        db.Users.Remove(userToDelete);

        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());

        var postgres = Assert.IsType<PostgresException>(ex.InnerException);
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, postgres.SqlState);
        Assert.Equal("FK_Beneficiaries_Users_UserId", postgres.ConstraintName);
    }

    [Fact]
    public async Task Balance_KeepsTwoDecimalPlaces()
    {
        int accountId;
        await using (var db = CreateContext())
        {
            var user = NewUser("decimal-owner");
            var account = NewAccount("GR0000000000000000000000002");
            account.Balance = 1234567890123456.78m;
            user.Accounts.Add(account);
            db.Users.Add(user);
            await db.SaveChangesAsync();
            accountId = account.Id;
        }

        await using var reader = CreateContext();
        var stored = await reader.Accounts.SingleAsync(a => a.Id == accountId);

        Assert.Equal(1234567890123456.78m, stored.Balance);
    }

    [Fact]
    public async Task ConcurrentAccountUpdates_SecondWriterIsRejected()
    {
        int accountId;
        await using (var db = CreateContext())
        {
            var user = NewUser("concurrency-owner");
            var account = NewAccount("GR0000000000000000000000003");
            account.Balance = 100m;
            user.Accounts.Add(account);
            db.Users.Add(user);
            await db.SaveChangesAsync();
            accountId = account.Id;
        }

        await using var first = CreateContext();
        await using var second = CreateContext();
        var firstCopy = await first.Accounts.SingleAsync(a => a.Id == accountId);
        var secondCopy = await second.Accounts.SingleAsync(a => a.Id == accountId);

        firstCopy.Balance -= 30m;
        await first.SaveChangesAsync();

        secondCopy.Balance -= 50m;

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => second.SaveChangesAsync());
    }

    // KAN-35: Transactions ledger table.

    [Fact]
    public async Task Transaction_IsStoredWithTwoDecimalsAndUtcCreatedAt()
    {
        var (from, to) = await CreateTwoAccountsAsync();
        var createdAt = new DateTime(2026, 12, 8, 10, 30, 15, DateTimeKind.Utc);

        int transactionId;
        await using (var db = CreateContext())
        {
            var transaction = NewTransaction(from, to, 1234567890123456.78m);
            transaction.CreatedAt = createdAt;
            transaction.Description = "Ενοίκιο";
            db.Transactions.Add(transaction);
            await db.SaveChangesAsync();
            transactionId = transaction.Id;
        }

        await using var reader = CreateContext();
        var stored = await reader.Transactions.SingleAsync(t => t.Id == transactionId);

        Assert.Equal(from, stored.FromAccountId);
        Assert.Equal(to, stored.ToAccountId);
        Assert.Equal(1234567890123456.78m, stored.Amount);
        Assert.Equal(createdAt, stored.CreatedAt);
        Assert.Equal(DateTimeKind.Utc, stored.CreatedAt.Kind);
        Assert.Equal("Ενοίκιο", stored.Description);
    }

    [Fact]
    public async Task Transaction_NonUtcCreatedAt_IsRejected()
    {
        var (from, to) = await CreateTwoAccountsAsync();

        await using var db = CreateContext();
        var transaction = NewTransaction(from, to, 10m);
        transaction.CreatedAt = new DateTime(2026, 12, 8, 10, 30, 0, DateTimeKind.Local);
        db.Transactions.Add(transaction);

        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        var inner = Assert.IsType<ArgumentException>(ex.InnerException);
        Assert.Contains("only UTC is supported", inner.Message);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public async Task Transaction_AmountMustBePositive(decimal amount)
    {
        var (from, to) = await CreateTwoAccountsAsync();

        await using var db = CreateContext();
        db.Transactions.Add(NewTransaction(from, to, amount));

        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        AssertConstraintViolation(ex, PostgresErrorCodes.CheckViolation, "CK_Transactions_Amount_Positive");
    }

    [Fact]
    public async Task Transaction_SameSourceAndDestination_IsRejected()
    {
        var (from, _) = await CreateTwoAccountsAsync();

        await using var db = CreateContext();
        db.Transactions.Add(NewTransaction(from, from, 10m));

        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        AssertConstraintViolation(ex, PostgresErrorCodes.CheckViolation, "CK_Transactions_DifferentAccounts");
    }

    [Fact]
    public async Task Transaction_UnknownAccount_IsRejected()
    {
        var (from, _) = await CreateTwoAccountsAsync();

        await using var db = CreateContext();
        db.Transactions.Add(NewTransaction(from, int.MaxValue, 10m));

        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        AssertConstraintViolation(ex, PostgresErrorCodes.ForeignKeyViolation, "FK_Transactions_Accounts_ToAccountId");
    }

    [Fact]
    public async Task Account_WithLedgerRows_CannotBeDeleted()
    {
        var (from, to) = await CreateTwoAccountsAsync();
        await using (var db = CreateContext())
        {
            db.Transactions.Add(NewTransaction(from, to, 10m));
            await db.SaveChangesAsync();
        }

        await using var deleter = CreateContext();
        var account = await deleter.Accounts.SingleAsync(a => a.Id == from);
        deleter.Accounts.Remove(account);

        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => deleter.SaveChangesAsync());
        AssertConstraintViolation(ex, PostgresErrorCodes.ForeignKeyViolation, "FK_Transactions_Accounts_FromAccountId");
    }

    // Makes sure the save failed because of this unique index, not some other database error.
    private static void AssertUniqueViolation(DbUpdateException ex, string indexName) =>
        AssertConstraintViolation(ex, PostgresErrorCodes.UniqueViolation, indexName);

    private static void AssertConstraintViolation(DbUpdateException ex, string sqlState, string constraintName)
    {
        var postgres = Assert.IsType<PostgresException>(ex.InnerException);
        Assert.Equal(sqlState, postgres.SqlState);
        Assert.Equal(constraintName, postgres.ConstraintName);
    }

    private static async Task<string> GetIndexDefinitionAsync(AppDbContext db, string indexName)
    {
        await db.Database.OpenConnectionAsync();
        await using var command = db.Database.GetDbConnection().CreateCommand();
        command.CommandText = """
            SELECT indexdef
            FROM pg_indexes
            WHERE schemaname = current_schema()
              AND tablename = 'Beneficiaries'
              AND indexname = @indexName
            """;
        var parameter = command.CreateParameter();
        parameter.ParameterName = "indexName";
        parameter.Value = indexName;
        command.Parameters.Add(parameter);

        var definition = await command.ExecuteScalarAsync();
        return Assert.IsType<string>(definition);
    }


    private async Task<(int From, int To)> CreateTwoAccountsAsync()
    {
        await using var db = CreateContext();
        var user = NewUser($"ledger-{Guid.NewGuid():N}");
        var from = NewAccount($"GR{Guid.NewGuid():N}");
        var to = NewAccount($"GR{Guid.NewGuid():N}");
        user.Accounts.Add(from);
        user.Accounts.Add(to);
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return (from.Id, to.Id);
    }

    private static Transaction NewTransaction(int fromAccountId, int toAccountId, decimal amount) => new()
    {
        FromAccountId = fromAccountId,
        ToAccountId = toAccountId,
        Amount = amount,
        CreatedAt = DateTime.UtcNow,
        Description = string.Empty
    };

    private AppDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(_postgres.ConnectionString)
            .Options);

    private static User NewUser(string username) => new()
    {
        Username = username,
        PasswordHash = "not-a-real-hash",
        Role = Role.Customer
    };

    private static Account NewAccount(string iban) => new()
    {
        Iban = iban,
        Balance = 0m,
        Currency = "EUR"
    };

    private static Beneficiary NewBeneficiary(string iban) => new()
    {
        Name = "Test beneficiary",
        Iban = iban
    };
}
