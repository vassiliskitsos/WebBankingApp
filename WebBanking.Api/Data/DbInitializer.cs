using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using WebBanking.Api.Data.Entities;

namespace WebBanking.Api.Data;

public static class DbInitializer
{
    public static async Task InitializeAsync(
        IServiceProvider services,
        bool seedData = true,
        CancellationToken cancellationToken = default)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        await db.Database.MigrateAsync(cancellationToken);

        if (seedData)
        {
            var passwordHasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<User>>();
            await SeedAsync(db, passwordHasher, cancellationToken);
        }
    }

    public static async Task SeedAsync(
        AppDbContext db,
        IPasswordHasher<User> passwordHasher,
        CancellationToken cancellationToken = default)
    {
        // Idempotent guard: only seed when the database has no users yet.
        if (await db.Users.AnyAsync(cancellationToken))
        {
            return;
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        try
        {
            // Re-check inside the transaction before inserting.
            if (await db.Users.AnyAsync(cancellationToken))
            {
                await transaction.RollbackAsync(cancellationToken);
                return;
            }

            var admin = new User
            {
                Username = "admin",
                Role = Role.Admin
            };
            admin.PasswordHash = passwordHasher.HashPassword(admin, "Admin123!");

            var alice = new User
            {
                Username = "customer1",
                Role = Role.Customer
            };
            alice.PasswordHash = passwordHasher.HashPassword(alice, "Customer123!");

            var aliceChecking = new Account
            {
                Iban = "GR1601101250000000012300695",
                Balance = 2500.00m,
                Currency = "EUR"
            };
            var aliceSavings = new Account
            {
                Iban = "GR4801401010101002100001234",
                Balance = 5000.00m,
                Currency = "EUR"
            };
            alice.Accounts.Add(aliceChecking);
            alice.Accounts.Add(aliceSavings);

            var bob = new User
            {
                Username = "customer2",
                Role = Role.Customer
            };
            bob.PasswordHash = passwordHasher.HashPassword(bob, "Customer123!");

            var bobChecking = new Account
            {
                Iban = "GR9608100010000001234567890",
                Balance = 1200.00m,
                Currency = "EUR"
            };
            bob.Accounts.Add(bobChecking);

            alice.Beneficiaries.Add(new Beneficiary
            {
                Name = "Δημήτρης Παπαδόπουλος",
                Iban = bobChecking.Iban
            });
            bob.Beneficiaries.Add(new Beneficiary
            {
                Name = "Μαρία Κωνσταντίνου",
                Iban = aliceChecking.Iban
            });

            db.Users.AddRange(admin, alice, bob);
            await db.SaveChangesAsync(cancellationToken);

            var now = DateTime.UtcNow;
            db.Transactions.AddRange(
                new Transaction
                {
                    FromAccountId = aliceChecking.Id,
                    ToAccountId = bobChecking.Id,
                    Amount = 150.00m,
                    CreatedAt = now.AddDays(-2),
                    Description = "Κοινόχρηστα Δεκεμβρίου"
                },
                new Transaction
                {
                    FromAccountId = bobChecking.Id,
                    ToAccountId = aliceChecking.Id,
                    Amount = 45.50m,
                    CreatedAt = now.AddDays(-1),
                    Description = "Επιστροφή εισιτηρίων"
                });

            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException ex)
            when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Another concurrent instance seeded the database first.
            await transaction.RollbackAsync(cancellationToken);
        }
    }
}
