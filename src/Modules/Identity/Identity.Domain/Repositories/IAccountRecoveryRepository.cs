using Identity.Domain.Entities;
using Identity.Domain.Enums;

namespace Identity.Domain.Repositories;

public interface IAccountRecoveryRepository
{
    Task<AccountRecoveryToken?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<AccountRecoveryToken?> GetByTokenAsync(string token, CancellationToken ct = default);
    Task<IReadOnlyList<AccountRecoveryToken>> GetAllAsync(CancellationToken ct = default);
    Task AddAsync(AccountRecoveryToken token, CancellationToken ct = default);
    Task UpdateAsync(AccountRecoveryToken token, CancellationToken ct = default);

    Task<bool> HasActiveTokenAsync(Guid userId, RecoveryTokenType type, CancellationToken ct = default) =>
        Task.FromResult(false);

    Task InvalidateActiveTokensAsync(Guid userId, RecoveryTokenType type, CancellationToken ct = default) =>
        Task.CompletedTask;
}
