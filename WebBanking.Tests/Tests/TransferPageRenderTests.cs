using Bunit;
using Microsoft.Extensions.DependencyInjection;
using WebBanking.Client.Pages;
using WebBanking.Client.Services.Interfaces;
using WebBanking.Contracts.Accounts;
using WebBanking.Contracts.Auth;
using WebBanking.Contracts.Common;
using WebBanking.Contracts.Transfers;

namespace WebBanking.Tests.Tests;

public sealed class TransferPageRenderTests
{
    private static readonly AccountDto Source = new(1, "GR1601101250000000012300695", 500m, "EUR");
    private static readonly AccountDto Other = new(2, "GR9608100010000001234567890", 20m, "EUR");
    private const string TargetIban = "GR1111111111111111111111111";

    [Fact]
    public void Render_WhileAccountsLoading_ShowsLoadingState()
    {
        var api = new StubApiClient { GetAccounts = () => new TaskCompletionSource<Result<IReadOnlyList<AccountDto>>>().Task };
        using var ctx = CreateContext(api);

        var cut = ctx.Render<TransferPage>();

        Assert.Contains("Φόρτωση λογαριασμών", cut.Markup);
    }

    [Fact]
    public void Render_WithAccounts_ListsOwnAccountsAsSources()
    {
        var api = new StubApiClient();
        using var ctx = CreateContext(api);

        var cut = ctx.Render<TransferPage>();

        var options = cut.WaitForElements("#fromAccount option");
        Assert.Equal(3, options.Count);
        Assert.Contains(Source.Iban, options[1].TextContent);
        Assert.Contains("500.00 EUR", options[1].TextContent);
        Assert.Contains(Other.Iban, options[2].TextContent);
    }

    [Fact]
    public void Render_WhenAccountsFail_ShowsErrorWithRetry()
    {
        var api = new StubApiClient
        {
            GetAccounts = () => Task.FromResult(Result<IReadOnlyList<AccountDto>>.Fail(
                new Error(ErrorType.Unprocessable, "Σφάλμα διακομιστή")))
        };
        using var ctx = CreateContext(api);

        var cut = ctx.Render<TransferPage>();

        cut.WaitForState(() => cut.Markup.Contains("Σφάλμα διακομιστή"));
        Assert.Contains("Δοκιμή ξανά", cut.Find("button").TextContent);
    }

    [Fact]
    public void Submit_EmptyForm_ShowsValidationMessagesAndDoesNotPost()
    {
        var api = new StubApiClient();
        using var ctx = CreateContext(api);
        var cut = ctx.Render<TransferPage>();
        cut.WaitForElement("form");

        cut.Find("form").Submit();

        Assert.Contains("Το αναγνωριστικό λογαριασμού προέλευσης είναι υποχρεωτικό.", cut.Markup);
        Assert.Contains("Το IBAN παραλήπτη είναι υποχρεωτικό.", cut.Markup);
        Assert.Contains("Το ποσό πρέπει να είναι μεγαλύτερο από 0.", cut.Markup);
        Assert.Empty(api.PostedRequests);
        Assert.Empty(cut.FindAll("[data-testid=transfer-confirmation]"));
    }

    [Fact]
    public void Submit_SameIbanAsSource_ShowsError()
    {
        var api = new StubApiClient();
        using var ctx = CreateContext(api);
        var cut = ctx.Render<TransferPage>();

        FillForm(cut, Source.Id, Source.Iban.ToLowerInvariant(), "10");
        cut.Find("form").Submit();

        Assert.Contains("πρέπει να είναι διαφορετικός", cut.Markup);
        Assert.Empty(cut.FindAll("[data-testid=transfer-confirmation]"));
    }

    [Fact]
    public void Submit_AmountWithMoreThanTwoDecimals_ShowsError()
    {
        var api = new StubApiClient();
        using var ctx = CreateContext(api);
        var cut = ctx.Render<TransferPage>();

        FillForm(cut, Source.Id, TargetIban, "10.555");
        cut.Find("form").Submit();

        Assert.Contains("έως δύο δεκαδικά ψηφία", cut.Markup);
    }

    [Fact]
    public void Submit_DescriptionOver200Chars_ShowsError()
    {
        var api = new StubApiClient();
        using var ctx = CreateContext(api);
        var cut = ctx.Render<TransferPage>();

        FillForm(cut, Source.Id, TargetIban, "10", new string('x', 201));
        cut.Find("form").Submit();

        Assert.Contains("έως 200 χαρακτήρες", cut.Markup);
    }

    [Fact]
    public void Submit_ValidForm_ShowsConfirmationWithoutPosting()
    {
        var api = new StubApiClient();
        using var ctx = CreateContext(api);
        var cut = ctx.Render<TransferPage>();

        FillForm(cut, Source.Id, "gr11 1111 1111 1111 1111 1111 111", "25.5", "Ενοίκιο");
        cut.Find("form").Submit();

        var summary = cut.Find("[data-testid=transfer-confirmation]").TextContent;
        Assert.Contains(Source.Iban, summary);
        Assert.Contains(TargetIban, summary);
        Assert.Contains("25.50 EUR", summary);
        Assert.Contains("Ενοίκιο", summary);
        Assert.Empty(api.PostedRequests);
    }

    [Fact]
    public void Back_FromConfirmation_KeepsEnteredValues()
    {
        var api = new StubApiClient();
        using var ctx = CreateContext(api);
        var cut = ctx.Render<TransferPage>();
        FillForm(cut, Source.Id, TargetIban, "25.5");
        cut.Find("form").Submit();

        cut.Find("[data-testid=back-to-form]").Click();

        Assert.Equal(TargetIban, cut.Find("#toIban").GetAttribute("value"));
        Assert.Equal("25.5", cut.Find("#amount").GetAttribute("value"));
        Assert.Empty(api.PostedRequests);
    }

    [Fact]
    public void Confirm_PostsNormalizedRequestAndShowsReceipt()
    {
        var api = new StubApiClient();
        using var ctx = CreateContext(api);
        var cut = ctx.Render<TransferPage>();
        FillForm(cut, Source.Id, "gr11 1111 1111 1111 1111 1111 111", "25.5", "  Ενοίκιο  ");
        cut.Find("form").Submit();

        cut.Find("[data-testid=confirm-transfer]").Click();

        cut.WaitForElement("[data-testid=transfer-success]");
        var (uri, request) = Assert.Single(api.PostedRequests);
        Assert.Equal("api/transfers", uri);
        Assert.Equal(Source.Id, request.FromAccountId);
        Assert.Equal(TargetIban, request.ToIban);
        Assert.Equal(25.5m, request.Amount);
        Assert.Equal("Ενοίκιο", request.Description);
        Assert.Contains("25.50", cut.Find("[data-testid=transfer-success]").TextContent);
        Assert.Equal(2, api.AccountLoads);
        Assert.Equal(string.Empty, cut.Find("#toIban").GetAttribute("value") ?? string.Empty);
    }

    [Fact]
    public void Confirm_WhilePending_DisablesButtonAndShowsProgress()
    {
        var pending = new TaskCompletionSource<Result<TransactionDto>>();
        var api = new StubApiClient { Transfer = _ => pending.Task };
        using var ctx = CreateContext(api);
        var cut = ctx.Render<TransferPage>();
        FillForm(cut, Source.Id, TargetIban, "10");
        cut.Find("form").Submit();

        cut.Find("[data-testid=confirm-transfer]").Click();

        var button = cut.Find("[data-testid=confirm-transfer]");
        Assert.True(button.HasAttribute("disabled"));
        Assert.Contains("Γίνεται μεταφορά", button.TextContent);
        Assert.True(cut.Find("[data-testid=back-to-form]").HasAttribute("disabled"));
    }

    [Fact]
    public void Confirm_WhenRejectedWith422_ShowsReasonAndKeepsForm()
    {
        var api = new StubApiClient
        {
            Transfer = _ => Task.FromResult(Result<TransactionDto>.Fail(
                new Error(ErrorType.Unprocessable, "Ανεπαρκές υπόλοιπο.")))
        };
        using var ctx = CreateContext(api);
        var cut = ctx.Render<TransferPage>();
        FillForm(cut, Source.Id, TargetIban, "999");
        cut.Find("form").Submit();

        cut.Find("[data-testid=confirm-transfer]").Click();

        var alert = cut.WaitForElement("[data-testid=transfer-rejected]");
        Assert.Contains("Ανεπαρκές υπόλοιπο.", alert.TextContent);
        Assert.Equal(TargetIban, cut.Find("#toIban").GetAttribute("value"));
        Assert.Empty(cut.FindAll("[data-testid=transfer-success]"));
    }

    [Fact]
    public void Confirm_WhenTargetNotFound_ShowsError()
    {
        var api = new StubApiClient
        {
            Transfer = _ => Task.FromResult(Result<TransactionDto>.Fail(
                new Error(ErrorType.NotFound, "Ο λογαριασμός δεν βρέθηκε.")))
        };
        using var ctx = CreateContext(api);
        var cut = ctx.Render<TransferPage>();
        FillForm(cut, Source.Id, TargetIban, "10");
        cut.Find("form").Submit();

        cut.Find("[data-testid=confirm-transfer]").Click();

        var alert = cut.WaitForElement("[data-testid=transfer-error]");
        Assert.Contains("Ο λογαριασμός δεν βρέθηκε.", alert.TextContent);
        Assert.Empty(cut.FindAll("[data-testid=transfer-rejected]"));
    }

    private static BunitContext CreateContext(StubApiClient api)
    {
        var ctx = new BunitContext();
        ctx.AddAuthorization().SetAuthorized("probeuser");
        ctx.Services.AddScoped<IApiClient>(_ => api);
        return ctx;
    }

    private static void FillForm(
        IRenderedComponent<TransferPage> cut,
        int fromAccountId,
        string toIban,
        string amount,
        string description = "")
    {
        cut.WaitForElement("form");
        cut.Find("#fromAccount").Change(fromAccountId.ToString());
        cut.Find("#toIban").Change(toIban);
        cut.Find("#amount").Change(amount);
        cut.Find("#description").Change(description);
    }

    private sealed class StubApiClient : IApiClient
    {
        public Func<Task<Result<IReadOnlyList<AccountDto>>>> GetAccounts { get; init; } =
            () => Task.FromResult(Result<IReadOnlyList<AccountDto>>.Ok([Source, Other]));

        public Func<TransferRequest, Task<Result<TransactionDto>>> Transfer { get; init; } =
            request => Task.FromResult(Result<TransactionDto>.Ok(new TransactionDto(
                10, request.FromAccountId, Source.Iban, 99, request.ToIban,
                request.Amount, DateTime.UtcNow, request.Description)));

        public List<(string Uri, TransferRequest Request)> PostedRequests { get; } = [];

        public int AccountLoads { get; private set; }

        public Task<Result<AuthResponse>> LoginAsync(
            LoginRequest request,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public async Task<Result<TResponse>> GetAsync<TResponse>(
            string uri,
            bool requiresAuth = true,
            CancellationToken cancellationToken = default)
        {
            AccountLoads++;
            var result = await GetAccounts();
            return result.IsSuccess
                ? Result<TResponse>.Ok((TResponse)(object)result.Value!)
                : Result<TResponse>.Fail(result.Error!);
        }

        public async Task<Result<TResponse>> PostAsync<TRequest, TResponse>(
            string uri,
            TRequest payload,
            bool requiresAuth = true,
            CancellationToken cancellationToken = default)
        {
            var request = (TransferRequest)(object)payload!;
            PostedRequests.Add((uri, request));
            var result = await Transfer(request);
            return result.IsSuccess
                ? Result<TResponse>.Ok((TResponse)(object)result.Value!)
                : Result<TResponse>.Fail(result.Error!);
        }

        public Task<Result> PostAsync<TRequest>(
            string uri,
            TRequest payload,
            bool requiresAuth = true,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }
}
