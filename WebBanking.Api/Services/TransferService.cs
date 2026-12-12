using WebBanking.Api.Data.Entities;
using WebBanking.Api.Services.Interfaces;
using WebBanking.Contracts.Common;
using WebBanking.Contracts.Transfers;

namespace WebBanking.Api.Services;

public sealed class TransferService(
    IAccountRepository accounts,
    ITransactionRepository transactions,
    IUnitOfWork unitOfWork) : ITransferService
{
    public async Task<Result<TransactionDto>> TransferAsync(
        int userId,
        TransferRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.FromAccountId <= 0)
        {
            return Result<TransactionDto>.Fail(new Error(
                ErrorType.Validation,
                "Ο λογαριασμός προέλευσης δεν είναι έγκυρος."));
        }

        if (request.Amount <= 0m)
        {
            return Result<TransactionDto>.Fail(new Error(
                ErrorType.Validation,
                "Το ποσό μεταφοράς πρέπει να είναι μεγαλύτερο από μηδέν."));
        }

        var normalizedToIban = request.ToIban?.Trim().ToUpperInvariant() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(normalizedToIban))
        {
            return Result<TransactionDto>.Fail(new Error(
                ErrorType.Validation,
                "Το IBAN του λογαριασμού προορισμού είναι υποχρεωτικό."));
        }

        var sourceAccount = await accounts.GetOwnedAsync(
            request.FromAccountId,
            userId,
            cancellationToken);

        if (sourceAccount is null)
        {
            return Result<TransactionDto>.Fail(new Error(
                ErrorType.NotFound,
                "Ο λογαριασμός προέλευσης δεν ανήκει στον χρήστη ή δεν βρέθηκε."));
        }

        var destinationAccount = await accounts.GetByIbanAsync(
            normalizedToIban,
            cancellationToken);

        if (destinationAccount is null)
        {
            return Result<TransactionDto>.Fail(new Error(
                ErrorType.NotFound,
                "Ο λογαριασμός προορισμού δεν βρέθηκε."));
        }

        if (sourceAccount.Id == destinationAccount.Id)
        {
            return Result<TransactionDto>.Fail(new Error(
                ErrorType.Validation,
                "Ο λογαριασμός προορισμού πρέπει να είναι διαφορετικός από τον λογαριασμό προέλευσης."));
        }

        if (!string.Equals(
                sourceAccount.Currency,
                destinationAccount.Currency,
                StringComparison.OrdinalIgnoreCase))
        {
            return Result<TransactionDto>.Fail(new Error(
                ErrorType.Validation,
                "Η μεταφορά επιτρέπεται μόνο μεταξύ λογαριασμών με το ίδιο νόμισμα."));
        }

        await unitOfWork.BeginAsync(cancellationToken);

        try
        {
            var firstLockId = Math.Min(sourceAccount.Id, destinationAccount.Id);
            var secondLockId = Math.Max(sourceAccount.Id, destinationAccount.Id);

            var firstLocked = await accounts.GetForUpdateAsync(firstLockId, cancellationToken);
            var secondLocked = await accounts.GetForUpdateAsync(secondLockId, cancellationToken);

            var lockedSource = firstLockId == sourceAccount.Id ? firstLocked : secondLocked;
            var lockedDestination = firstLockId == destinationAccount.Id ? firstLocked : secondLocked;

            if (lockedSource is null || lockedSource.UserId != userId)
            {
                await unitOfWork.RollbackAsync(cancellationToken);
                return Result<TransactionDto>.Fail(new Error(
                    ErrorType.NotFound,
                    "Ο λογαριασμός προέλευσης δεν ανήκει στον χρήστη."));
            }

            if (lockedDestination is null)
            {
                await unitOfWork.RollbackAsync(cancellationToken);
                return Result<TransactionDto>.Fail(new Error(
                    ErrorType.NotFound,
                    "Ο λογαριασμός προορισμού δεν βρέθηκε."));
            }

            if (lockedSource.Balance < request.Amount)
            {
                await unitOfWork.RollbackAsync(cancellationToken);
                return Result<TransactionDto>.Fail(new Error(
                    ErrorType.Unprocessable,
                    "Ανεπαρκές υπόλοιπο στον λογαριασμό προέλευσης."));
            }

            lockedSource.Balance -= request.Amount;
            lockedDestination.Balance += request.Amount;

            accounts.Update(lockedSource);
            accounts.Update(lockedDestination);

            var transaction = new Transaction
            {
                FromAccountId = lockedSource.Id,
                ToAccountId = lockedDestination.Id,
                Amount = request.Amount,
                CreatedAt = DateTime.UtcNow,
                Description = request.Description?.Trim() ?? string.Empty
            };

            transactions.Add(transaction);

            await unitOfWork.CommitAsync(cancellationToken);

            var dto = new TransactionDto(
                transaction.Id,
                lockedSource.Id,
                lockedSource.Iban,
                lockedDestination.Id,
                lockedDestination.Iban,
                transaction.Amount,
                transaction.CreatedAt,
                transaction.Description);

            return Result<TransactionDto>.Ok(dto);
        }
        catch
        {
            await unitOfWork.RollbackAsync(cancellationToken);
            throw;
        }
    }
}
