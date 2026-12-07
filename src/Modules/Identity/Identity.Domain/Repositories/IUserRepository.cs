using Identity.Domain.Entities;

namespace Identity.Domain.Repositories;

public interface IUserRepository
{
    Task<User?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<User?> GetByEmailAsync(string email, CancellationToken ct = default);
    Task<User?> GetByDisplayNameAsync(string displayName, CancellationToken ct = default);
    Task<User?> GetByIdentifierAsync(string identifier, CancellationToken ct = default);
    Task<User?> GetBySteamIdAsync(ulong steamId, CancellationToken ct = default);
    Task<User?> GetByTwitchLoginAsync(string twitchLogin, CancellationToken ct = default);
    Task<IReadOnlyList<User>> GetActiveStreamersAsync(CancellationToken ct = default);
    Task TouchTwitchLastLiveAtAsync(IReadOnlyCollection<Guid> userIds, DateTime lastLiveAtUtc, CancellationToken ct = default);
    Task<bool> ExistsByEmailAsync(string email, CancellationToken ct = default);
    Task<bool> ExistsByDisplayNameAsync(string displayName, CancellationToken ct = default);
    Task<bool> ExistsBySteamIdAsync(ulong steamId, CancellationToken ct = default);
    Task AddAsync(User user, CancellationToken ct = default);
    Task UpdateAsync(User user, CancellationToken ct = default);
    Task<IReadOnlyList<User>> GetAllAsync(CancellationToken ct = default);
}
