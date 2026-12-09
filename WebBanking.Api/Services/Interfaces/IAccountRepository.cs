using WebBanking.Api.Data.Entities;

namespace WebBanking.Api.Services.Interfaces;

public interface IAccountRepository
{
    Task<IReadOnlyList<Account>> GetByUserIdAsync(
        int userId,
        CancellationToken cancellationToken = default);

    Task<Account?> GetOwnedAsync(
        int accountId,
        int userId,
        CancellationToken cancellationToken = default);

    Task<Account?> GetByIbanAsync(
        string iban,
        CancellationToken cancellationToken = default);

    Task<Account?> GetForUpdateAsync(
        int accountId,
        CancellationToken cancellationToken = default);

    void Update(Account account);
}
