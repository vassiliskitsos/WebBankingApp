using WebBanking.Api.Data.Entities;

namespace WebBanking.Api.Services.Interfaces;

public interface ITransactionRepository
{
    void Add(Transaction transaction);
}
