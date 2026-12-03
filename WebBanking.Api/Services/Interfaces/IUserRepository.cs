using WebBanking.Api.Data.Entities;

namespace WebBanking.Api.Services.Interfaces;

public interface IUserRepository
{
    Task<User?> GetByUsernameAsync(
        string username,
        CancellationToken cancellationToken = default);

    Task<bool> UsernameExistsAsync(
        string username,
        CancellationToken cancellationToken = default);

    Task<int> CreateAsync(
        User user,
        CancellationToken cancellationToken = default);
}
