using Identity.Domain.Entities;

namespace Identity.Domain.Repositories;

public interface IRefreshTokenRepository
{
    Task<RefreshToken?> GetByTokenHashAsync(string tokenHash, CancellationToken ct = default);
    Task AddAsync(RefreshToken refreshToken, CancellationToken ct = default);
    Task UpdateAsync(RefreshToken refreshToken, CancellationToken ct = default);
    Task RevokeFamilyAsync(Guid familyId, DateTime utcNow, string reason, CancellationToken ct = default);
    Task RevokeAllForUserAsync(Guid userId, DateTime utcNow, string reason, CancellationToken ct = default);
}
