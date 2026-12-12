using System.Diagnostics;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using Testcontainers.PostgreSql;
using WebBanking.Api.Data;
using WebBanking.Api.Data.Entities;

namespace WebBanking.Tests.Infrastructure;

// end to end tests: real API, real PostgreSQL (Testcontainers), real browser
public sealed class E2EFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:16")
        .WithDatabase("webbanking_e2e")
        .WithUsername("webbanking")
        .WithPassword("test-only-password")
        .Build();

    private E2EApiFactory? _api;
    private IPlaywright? _playwright;
    private string? _publishFolder;

    public string ApiBaseUrl { get; private set; } = null!;

    public IBrowser Browser { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        try
        {
            await StartAsync();
        }
        catch
        {
            // clean up whatever was started before the failure, including a partial publish
            try
            {
                await DisposeAsync();
            }
            catch
            {
                // a cleanup failure must not hide the original startup error
            }

            throw;
        }
    }

    private async Task StartAsync()
    {
        await _postgres.StartAsync();

        _publishFolder = Path.Combine(Path.GetTempPath(), $"webbanking-e2e-client-{Guid.NewGuid():N}");
        var clientFolder = await Task.Run(() => PublishClient(_publishFolder));

        _api = new E2EApiFactory(clientFolder, _postgres.GetConnectionString());
        _api.UseKestrel(0);
        _api.StartServer();

        await using (var scope = _api.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();
        }

        using var client = _api.CreateClient();
        ApiBaseUrl = client.BaseAddress!.ToString().TrimEnd('/');

        // the published client reads its API address from appsettings.json, so point it at this server
        await File.WriteAllTextAsync(Path.Combine(clientFolder, "appsettings.json"),
            JsonSerializer.Serialize(new { ApiBaseUrl }));

        // downloads chromium if not installed
        var exitCode = await Task.Run(() => Microsoft.Playwright.Program.Main(["install", "chromium"]));
        if (exitCode != 0)
        {
            throw new InvalidOperationException($"Η εγκατάσταση του Chromium απέτυχε (κωδικός {exitCode}).");
        }

        _playwright = await Playwright.CreateAsync();
        Browser = await _playwright.Chromium.LaunchAsync();
    }

    // there is no API for opening accounts yet, so tests that need money seed them in the database
    public async Task<Account> SeedAccountAsync(string username, decimal balance, string currency = "EUR")
    {
        await using var scope = _api!.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var user = await db.Users.SingleAsync(u => u.Username == username);
        var account = new Account
        {
            UserId = user.Id,
            Iban = NewIban(),
            Balance = balance,
            Currency = currency
        };

        db.Accounts.Add(account);
        await db.SaveChangesAsync();
        return account;
    }

    public async Task<decimal> GetBalanceAsync(int accountId)
    {
        await using var scope = _api!.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        return await db.Accounts
            .Where(a => a.Id == accountId)
            .Select(a => a.Balance)
            .SingleAsync();
    }

    // IBANs are unique and the database is shared by all E2E tests, so each one is random
    public static string NewIban() =>
        "GR" + string.Concat(Enumerable.Range(0, 25).Select(_ => Random.Shared.Next(10)));

    public async Task DisposeAsync()
    {
        try
        {
            if (Browser is not null)
            {
                await Browser.DisposeAsync();
                Browser = null!;
            }

            _playwright?.Dispose();
            _playwright = null;

            if (_api is not null)
            {
                await _api.DisposeAsync();
                _api = null;
            }

            await _postgres.DisposeAsync();
        }
        finally
        {
            // the host is disposed first, so it no longer serves files from this folder
            if (_publishFolder is not null && Directory.Exists(_publishFolder))
            {
                Directory.Delete(_publishFolder, recursive: true);
            }

            _publishFolder = null;
        }
    }

    private static string PublishClient(string output)
    {
        var clientProject = Path.Combine(FindRepositoryRoot(), "WebBanking.Client");

        using var publish = Process.Start("dotnet", $"publish \"{clientProject}\" -c Debug -o \"{output}\" --nologo -v q")
            ?? throw new InvalidOperationException("Δεν ξεκίνησε το dotnet publish.");
        publish.WaitForExit();

        if (publish.ExitCode != 0)
        {
            throw new InvalidOperationException($"Το publish του client απέτυχε (κωδικός {publish.ExitCode}).");
        }

        return Path.Combine(output, "wwwroot");
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (!File.Exists(Path.Combine(directory.FullName, "WebBanking.slnx")))
        {
            directory = directory.Parent
                ?? throw new DirectoryNotFoundException("Δεν βρέθηκε το WebBanking.slnx πάνω από τον φάκελο των tests.");
        }

        return directory.FullName;
    }
}

[CollectionDefinition(Name)]
public sealed class E2ECollection : ICollectionFixture<E2EFixture>
{
    public const string Name = "e2e";
}
