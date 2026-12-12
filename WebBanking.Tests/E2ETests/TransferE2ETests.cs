using Microsoft.Playwright;
using WebBanking.Tests.Infrastructure;
using static WebBanking.Tests.Infrastructure.E2EAuthHelpers;

namespace WebBanking.Tests.E2ETests;

// KAN-32: the Blazor transfer form against the real API and PostgreSQL, no mocked responses
[Collection(E2ECollection.Name)]
public sealed class TransferE2ETests
{
    private readonly E2EFixture _fixture;

    public TransferE2ETests(E2EFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task Transfer_WithEnoughBalance_ShowsReceiptAndMovesMoney()
    {
        var sender = await RegisterUserAsync(_fixture);
        var recipient = await RegisterUserAsync(_fixture);
        var from = await _fixture.SeedAccountAsync(sender, 500.00m);
        var to = await _fixture.SeedAccountAsync(recipient, 100.00m);

        await using var context = await _fixture.Browser.NewContextAsync();
        var page = await context.NewPageAsync();
        await SignInAsync(page, _fixture, sender);
        await OpenTransferPageFromNavAsync(page);

        // the user types the IBAN the way it is printed, with spaces and lower case
        await FillTransferFormAsync(page, from.Id, SpacedLowerCase(to.Iban), "125.50", "Ενοίκιο Δεκεμβρίου");
        await page.ClickAsync("button[type=submit]");

        var confirmation = page.Locator("[data-testid=transfer-confirmation]");
        await Assertions.Expect(confirmation).ToContainTextAsync(to.Iban);
        await Assertions.Expect(confirmation).ToContainTextAsync("125.50 EUR");

        // nothing is sent before the user confirms
        Assert.Equal(500.00m, await _fixture.GetBalanceAsync(from.Id));

        await page.ClickAsync("[data-testid=confirm-transfer]");

        var success = page.Locator("[data-testid=transfer-success]");
        await Assertions.Expect(success).ToBeVisibleAsync(new() { Timeout = UiTimeout });
        await Assertions.Expect(success).ToContainTextAsync("125.50");
        await Assertions.Expect(success).ToContainTextAsync(to.Iban);

        Assert.Equal(374.50m, await _fixture.GetBalanceAsync(from.Id));
        Assert.Equal(225.50m, await _fixture.GetBalanceAsync(to.Id));

        // the source list is reloaded with the new balance
        await Assertions.Expect(page.Locator("#fromAccount")).ToContainTextAsync("374.50 EUR");
    }

    [Fact]
    public async Task Transfer_WithInsufficientBalance_Shows422ReasonAndChangesNothing()
    {
        var sender = await RegisterUserAsync(_fixture);
        var recipient = await RegisterUserAsync(_fixture);
        var from = await _fixture.SeedAccountAsync(sender, 50.00m);
        var to = await _fixture.SeedAccountAsync(recipient, 100.00m);

        await using var context = await _fixture.Browser.NewContextAsync();
        var page = await context.NewPageAsync();
        await SignInAsync(page, _fixture, sender);
        await page.GotoAsync($"{_fixture.ApiBaseUrl}/transfer");

        await FillTransferFormAsync(page, from.Id, to.Iban, "75.00");
        await page.ClickAsync("button[type=submit]");
        await page.ClickAsync("[data-testid=confirm-transfer]");

        var rejected = page.Locator("[data-testid=transfer-rejected]");
        await Assertions.Expect(rejected).ToBeVisibleAsync(new() { Timeout = UiTimeout });
        await Assertions.Expect(rejected).ToContainTextAsync("Ανεπαρκές υπόλοιπο");

        // the form comes back with what the user typed
        await Assertions.Expect(page.Locator("#toIban")).ToHaveValueAsync(to.Iban);
        await Assertions.Expect(page.Locator("[data-testid=transfer-success]")).ToHaveCountAsync(0);

        Assert.Equal(50.00m, await _fixture.GetBalanceAsync(from.Id));
        Assert.Equal(100.00m, await _fixture.GetBalanceAsync(to.Id));
    }

    [Fact]
    public async Task Transfer_ToUnknownIban_ShowsNotFoundError()
    {
        var sender = await RegisterUserAsync(_fixture);
        var from = await _fixture.SeedAccountAsync(sender, 500.00m);

        await using var context = await _fixture.Browser.NewContextAsync();
        var page = await context.NewPageAsync();
        await SignInAsync(page, _fixture, sender);
        await page.GotoAsync($"{_fixture.ApiBaseUrl}/transfer");

        await FillTransferFormAsync(page, from.Id, E2EFixture.NewIban(), "10.00");
        await page.ClickAsync("button[type=submit]");
        await page.ClickAsync("[data-testid=confirm-transfer]");

        var error = page.Locator("[data-testid=transfer-error]");
        await Assertions.Expect(error).ToBeVisibleAsync(new() { Timeout = UiTimeout });
        await Assertions.Expect(error).ToContainTextAsync("Ο λογαριασμός προορισμού δεν βρέθηκε.");

        Assert.Equal(500.00m, await _fixture.GetBalanceAsync(from.Id));
    }

    [Fact]
    public async Task Transfer_WithInvalidInput_ShowsValidationMessagesWithoutCallingApi()
    {
        var sender = await RegisterUserAsync(_fixture);
        var from = await _fixture.SeedAccountAsync(sender, 500.00m);

        await using var context = await _fixture.Browser.NewContextAsync();
        var page = await context.NewPageAsync();
        await SignInAsync(page, _fixture, sender);
        await page.GotoAsync($"{_fixture.ApiBaseUrl}/transfer");

        var transferCalls = 0;
        page.Request += (_, request) =>
        {
            if (request.Url.Contains("/api/transfers", StringComparison.Ordinal))
            {
                transferCalls++;
            }
        };

        // the only account is preselected, so try sending to itself with no amount
        await Assertions.Expect(page.Locator("#fromAccount")).ToHaveValueAsync(from.Id.ToString(), new() { Timeout = UiTimeout });
        await page.FillAsync("#toIban", from.Iban);
        await page.ClickAsync("button[type=submit]");

        await Assertions.Expect(page.GetByText("Το ποσό πρέπει να είναι μεγαλύτερο από 0.")).ToBeVisibleAsync();
        await Assertions.Expect(page.GetByText("πρέπει να είναι διαφορετικός", new() { Exact = false })).ToBeVisibleAsync();
        await Assertions.Expect(page.Locator("[data-testid=transfer-confirmation]")).ToHaveCountAsync(0);
        Assert.Equal(0, transferCalls);
    }

    [Fact]
    public async Task TransferPage_WhenSignedOut_RedirectsToLogin()
    {
        await using var context = await _fixture.Browser.NewContextAsync();
        var page = await context.NewPageAsync();

        await page.GotoAsync($"{_fixture.ApiBaseUrl}/transfer");

        await page.WaitForURLAsync("**/login", new() { Timeout = UiTimeout });
    }

    private static async Task OpenTransferPageFromNavAsync(IPage page)
    {
        await page.GetByRole(AriaRole.Navigation)
            .GetByRole(AriaRole.Link, new() { Name = "Μεταφορά" })
            .ClickAsync();
        await page.WaitForURLAsync("**/transfer", new() { Timeout = UiTimeout });
    }

    private static async Task FillTransferFormAsync(
        IPage page,
        int fromAccountId,
        string toIban,
        string amount,
        string description = "")
    {
        var source = page.Locator("#fromAccount");
        await Assertions.Expect(source).ToBeVisibleAsync(new() { Timeout = UiTimeout });
        await source.SelectOptionAsync(fromAccountId.ToString());
        await page.FillAsync("#toIban", toIban);
        await page.FillAsync("#amount", amount);
        await page.FillAsync("#description", description);
    }

    private static string SpacedLowerCase(string iban) =>
        string.Join(' ', iban.ToLowerInvariant().Chunk(4).Select(c => new string(c)));
}
