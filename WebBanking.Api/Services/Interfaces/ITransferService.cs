using WebBanking.Contracts.Common;
using WebBanking.Contracts.Transfers;

namespace WebBanking.Api.Services.Interfaces;

public interface ITransferService
{
    Task<Result<TransactionDto>> TransferAsync(
        int userId,
        TransferRequest request,
        CancellationToken cancellationToken = default);
}
