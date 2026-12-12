using Microsoft.EntityFrameworkCore.Storage;
using WebBanking.Api.Services.Interfaces;

namespace WebBanking.Api.Data;

// Repositories only stage changes on the shared, scoped AppDbContext.
// This class writes them, so a debit, a credit and the ledger row land in one database transaction.
public sealed class UnitOfWork(AppDbContext db) : IUnitOfWork
{
    private IDbContextTransaction? _transaction;

    public async Task BeginAsync(CancellationToken cancellationToken = default)
    {
        if (_transaction is not null)
        {
            throw new InvalidOperationException("A transaction is already in progress.");
        }

        _transaction = await db.Database.BeginTransactionAsync(cancellationToken);
    }

    public async Task CommitAsync(CancellationToken cancellationToken = default)
    {
        // Without BeginAsync, SaveChanges is already atomic on its own.
        // If it throws, the transaction stays open so the caller can roll it back.
        await db.SaveChangesAsync(cancellationToken);

        if (_transaction is null)
        {
            return;
        }

        await _transaction.CommitAsync(cancellationToken);
        await DisposeTransactionAsync();
    }

    public async Task RollbackAsync(CancellationToken cancellationToken = default)
    {
        // Safe to call more than once, e.g. from a failure branch and then from a catch block.
        if (_transaction is not null)
        {
            await _transaction.RollbackAsync(cancellationToken);
            await DisposeTransactionAsync();
        }

        // Drop the staged changes so nothing from the failed attempt is saved later.
        db.ChangeTracker.Clear();
    }

    private async Task DisposeTransactionAsync()
    {
        await _transaction!.DisposeAsync();
        _transaction = null;
    }
}
