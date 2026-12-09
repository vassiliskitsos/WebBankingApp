using WebBanking.Api.Data.Entities;
using WebBanking.Api.Services.Interfaces;

namespace WebBanking.Api.Data.Repositories;

public sealed class TransactionRepository(AppDbContext db)
    : ITransactionRepository
{
    public void Add(Transaction transaction)
    {
        db.Transactions.Add(transaction);
    }
}
