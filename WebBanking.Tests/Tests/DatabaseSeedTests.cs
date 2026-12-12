using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using WebBanking.Api.Data;
using WebBanking.Api.Data.Entities;
using WebBanking.Tests.Infrastructure;

namespace WebBanking.Tests.Tests;

public sealed class DatabaseSeedTests : IClassFixture<PostgresFixture>
{
    private readonly PostgresFixture _postgres;

    public DatabaseSeedTests(PostgresFixture postgres)
    {
        _postgres = postgres;
    }

    [Fact]
    public async Task InitializeAsync_AppliesMigrationsAndSeedsIdempotently()
    {
        var services = new ServiceCollection();
        services.AddDbContext<AppDbContext>(options =>
            options.UseNpgsql(_postgres.ConnectionString));
        services.AddScoped<IPasswordHasher<User>, PasswordHasher<User>>();

        await using var provider = services.BuildServiceProvider();

        // First run: applies migrations and inserts seed data.
        await DbInitializer.InitializeAsync(provider, seedData: true);

        // Second run: must be a safe no-op without duplicating records.
        await DbInitializer.InitializeAsync(provider, seedData: true);

        await using var scope = provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<User>>();

        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
        Assert.False(db.Database.HasPendingModelChanges());

        var users = await db.Users
            .Include(u => u.Accounts)
            .Include(u => u.Beneficiaries)
            .ToListAsync();

        Assert.Equal(3, users.Count);

        var admin = Assert.Single(users, u => u.Username == "admin");
        Assert.Equal(Role.Admin, admin.Role);
        Assert.NotEqual("Admin123!", admin.PasswordHash);
        Assert.Equal(
            PasswordVerificationResult.Success,
            hasher.VerifyHashedPassword(admin, admin.PasswordHash, "Admin123!"));

        var customer1 = Assert.Single(users, u => u.Username == "customer1");
        Assert.Equal(Role.Customer, customer1.Role);
        Assert.Equal(2, customer1.Accounts.Count);
        Assert.Single(customer1.Beneficiaries);
        Assert.Equal(
            PasswordVerificationResult.Success,
            hasher.VerifyHashedPassword(customer1, customer1.PasswordHash, "Customer123!"));

        var customer2 = Assert.Single(users, u => u.Username == "customer2");
        Assert.Equal(Role.Customer, customer2.Role);
        Assert.Single(customer2.Accounts);
        Assert.Single(customer2.Beneficiaries);

        var transactions = await db.Transactions.ToListAsync();
        Assert.Equal(2, transactions.Count);
        Assert.All(transactions, t => Assert.Equal(DateTimeKind.Utc, t.CreatedAt.Kind));
    }
}
