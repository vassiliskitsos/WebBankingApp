using WebBanking.Api.Data.Entities;
using WebBanking.Api.Services.Interfaces;

namespace WebBanking.Api.Data.Repositories;

// Stages ledger rows only. IUnitOfWork.CommitAsync writes them (README section 3.4).
public sealed class TransactionRepository(AppDbContext db)
    : ITransactionRepository
{
    public void Add(Transaction transaction)
    {
        db.Transactions.Add(transaction);
    }
}
