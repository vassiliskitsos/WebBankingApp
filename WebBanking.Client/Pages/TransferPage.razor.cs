using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.Logging;
using WebBanking.Client.Services.Interfaces;
using WebBanking.Contracts.Accounts;
using WebBanking.Contracts.Common;
using WebBanking.Contracts.Transfers;

namespace WebBanking.Client.Pages;

public partial class TransferPage
{
    private const string GenericSubmitError =
        "Δεν ήταν δυνατή η ολοκλήρωση της μεταφοράς. Δοκιμάστε ξανά.";

    [Inject]
    private IApiClient ApiClient { get; set; } = default!;

    [Inject]
    private AuthenticationStateProvider AuthStateProvider { get; set; } = default!;

    [Inject]
    private NavigationManager Navigation { get; set; } = default!;

    [Inject]
    private ILogger<TransferPage> Logger { get; set; } = default!;

    private IReadOnlyList<AccountDto>? accounts;
    private bool isLoadingAccounts = true;
    private bool isUnauthorized;
    private string? accountsError;

    private TransferFormModel model = new();
    private EditContext editContext = null!;
    private ValidationMessageStore messageStore = null!;

    private bool isConfirming;
    private bool isSubmitting;
    private TransferRequest? pendingRequest;
    private TransactionDto? receipt;
    private string? rejectionMessage;
    private string? submitError;

    private AccountDto? SelectedAccount =>
        accounts?.FirstOrDefault(a => a.Id == model.FromAccountId);

    protected override async Task OnInitializedAsync()
    {
        ResetForm();

        var state = await AuthStateProvider.GetAuthenticationStateAsync();
        if (state.User.Identity?.IsAuthenticated != true)
        {
            isLoadingAccounts = false;
            Navigation.NavigateTo("login");
            return;
        }

        await LoadAccountsAsync();
    }

    private void ResetForm()
    {
        model = new TransferFormModel();
        editContext = new EditContext(model);
        messageStore = new ValidationMessageStore(editContext);

        // Clear a rule error for a field as soon as the user edits that field.
        // Also drop the stale server rejection / submit error banners.
        editContext.OnFieldChanged += (_, args) =>
        {
            messageStore.Clear(args.FieldIdentifier);
            rejectionMessage = null;
            submitError = null;
        };
    }

    private async Task LoadAccountsAsync()
    {
        isLoadingAccounts = true;
        accountsError = null;
        isUnauthorized = false;

        try
        {
            var result = await ApiClient.GetAsync<IReadOnlyList<AccountDto>>("api/accounts");

            if (result.IsSuccess)
            {
                accounts = result.Value;

                // Preselect the only account, the common case for a new customer.
                if (accounts is { Count: 1 } && model.FromAccountId == 0)
                {
                    model.FromAccountId = accounts[0].Id;
                }
            }
            else
            {
                accounts = null;
                isUnauthorized = result.Error!.Type == ErrorType.Unauthorized;
                accountsError = isUnauthorized
                    ? "Η συνεδρία σας έχει λήξει. Παρακαλούμε συνδεθείτε ξανά."
                    : result.Error.Message;
            }
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Failed to load accounts on the transfer page.");
            accounts = null;
            accountsError = "Δεν ήταν δυνατή η φόρτωση των λογαριασμών. Δοκιμάστε ξανά.";
        }
        finally
        {
            isLoadingAccounts = false;
        }
    }

    private void HandleSubmit(EditContext context)
    {
        receipt = null;
        rejectionMessage = null;
        submitError = null;
        messageStore.Clear();

        var request = new TransferRequest
        {
            FromAccountId = model.FromAccountId,
            ToIban = NormalizeIban(model.ToIban),
            Amount = model.Amount ?? 0m,
            Description = model.Description.Trim()
        };

        // The rules come from the shared TransferRequest DTO, so the form and
        // the API use the same rules and messages.
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(request, new ValidationContext(request), results, validateAllProperties: true);

        foreach (var result in results)
        {
            foreach (var member in result.MemberNames)
            {
                AddError(member, result.ErrorMessage ?? string.Empty);
            }
        }

        if (model.Amount is { } amount && amount > 0 && decimal.Round(amount, 2) != amount)
        {
            AddError(nameof(TransferFormModel.Amount), "Το ποσό μπορεί να έχει έως δύο δεκαδικά ψηφία.");
        }

        if (model.FromAccountId != 0 && SelectedAccount is null)
        {
            AddError(nameof(TransferFormModel.FromAccountId), "Επιλέξτε έναν από τους λογαριασμούς σας.");
        }

        if (SelectedAccount is { } source &&
            !string.IsNullOrEmpty(request.ToIban) &&
            string.Equals(NormalizeIban(source.Iban), request.ToIban, StringComparison.Ordinal))
        {
            AddError(nameof(TransferFormModel.ToIban), "Ο λογαριασμός παραλήπτη πρέπει να είναι διαφορετικός από τον λογαριασμό προέλευσης.");
        }

        context.NotifyValidationStateChanged();

        if (context.GetValidationMessages().Any())
        {
            return;
        }

        pendingRequest = request;
        isConfirming = true;
    }

    private void BackToForm()
    {
        isConfirming = false;
        pendingRequest = null;
    }

    private async Task ConfirmAsync()
    {
        if (pendingRequest is null || isSubmitting)
        {
            return;
        }

        isSubmitting = true;
        rejectionMessage = null;
        submitError = null;

        try
        {
            var result = await ApiClient.PostAsync<TransferRequest, TransactionDto>(
                "api/transfers",
                pendingRequest);

            if (result.IsSuccess)
            {
                receipt = result.Value;
                isConfirming = false;
                pendingRequest = null;
                var previousFromAccountId = model.FromAccountId;
                ResetForm();

                // Balances changed: refresh them for the next transfer.
                await LoadAccountsAsync();

                // Keep the chosen source account if it still exists.
                if (model.FromAccountId == 0 &&
                    accounts?.Any(a => a.Id == previousFromAccountId) == true)
                {
                    model.FromAccountId = previousFromAccountId;
                }

                return;
            }

            // Keep what the user typed, so they can fix it and try again.
            isConfirming = false;

            switch (result.Error!.Type)
            {
                case ErrorType.Unprocessable:
                    rejectionMessage = result.Error.Message;
                    break;
                case ErrorType.Unauthorized:
                    submitError = "Η συνεδρία σας έχει λήξει. Παρακαλούμε συνδεθείτε ξανά.";
                    break;
                default:
                    submitError = string.IsNullOrWhiteSpace(result.Error.Message)
                        ? GenericSubmitError
                        : result.Error.Message;
                    break;
            }
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Transfer request failed.");
            isConfirming = false;
            submitError = GenericSubmitError;
        }
        finally
        {
            isSubmitting = false;
        }
    }

    private void AddError(string member, string message)
    {
        messageStore.Add(new FieldIdentifier(model, member), message);
    }

    private static string NormalizeIban(string? iban) =>
        string.Concat((iban ?? string.Empty).Where(c => !char.IsWhiteSpace(c)))
            .ToUpperInvariant();

    private static string FormatAmount(decimal amount) =>
        amount.ToString("N2", CultureInfo.InvariantCulture);

    public sealed class TransferFormModel
    {
        public int FromAccountId { get; set; }

        public string ToIban { get; set; } = string.Empty;

        public decimal? Amount { get; set; }

        public string Description { get; set; } = string.Empty;
    }
}
