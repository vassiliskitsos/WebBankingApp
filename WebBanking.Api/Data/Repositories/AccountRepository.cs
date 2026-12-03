using Microsoft.EntityFrameworkCore;
using WebBanking.Api.Data.Entities;
using WebBanking.Api.Services.Interfaces;

namespace WebBanking.Api.Data.Repositories;

public sealed class AccountRepository(AppDbContext db)
    : IAccountRepository
{
    public async Task<IReadOnlyList<Account>> GetByUserIdAsync(
        int userId,
        CancellationToken cancellationToken = default)
    {
        return await db.Accounts
            .AsNoTracking()
            .Where(account => account.UserId == userId)
            .OrderBy(account => account.Id)
            .ToListAsync(cancellationToken);
    }

    public async Task<Account?> GetOwnedAsync(
        int accountId,
        int userId,
        CancellationToken cancellationToken = default)
    {
        return await db.Accounts
            .AsNoTracking()
            .FirstOrDefaultAsync(
                account => account.Id == accountId && account.UserId == userId,
                cancellationToken);
    }

    public async Task<Account?> GetByIbanAsync(
        string iban,
        CancellationToken cancellationToken = default)
    {
        var normalized = iban.Trim().ToUpperInvariant();

        return await db.Accounts
            .AsNoTracking()
            .FirstOrDefaultAsync(
                account => account.Iban.ToUpper() == normalized,
                cancellationToken);
    }

    public async Task<Account?> GetForUpdateAsync(
        int accountId,
        CancellationToken cancellationToken = default)
    {
        var results = await db.Accounts
            .FromSqlInterpolated($"SELECT *, xmin FROM \"Accounts\" WHERE \"Id\" = {accountId} FOR UPDATE")
            .ToListAsync(cancellationToken);

        return results.SingleOrDefault();
    }

    public void Update(Account account)
    {
        db.Accounts.Update(account);
    }
}
