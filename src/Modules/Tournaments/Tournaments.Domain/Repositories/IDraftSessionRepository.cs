using Tournaments.Domain.Entities;

namespace Tournaments.Domain.Repositories;

public interface IDraftSessionRepository
{
    Task<DraftSession?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<DraftSession?> GetByTournamentIdAsync(Guid tournamentId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<DraftSession>> GetAllAsync(CancellationToken cancellationToken = default);
    async Task<IReadOnlyDictionary<Guid, DraftSession>> GetByIdsAsync(
        IReadOnlyCollection<Guid> ids,
        CancellationToken cancellationToken = default)
    {
        if (ids.Count == 0)
            return new Dictionary<Guid, DraftSession>();

        var idSet = ids as IReadOnlySet<Guid> ?? new HashSet<Guid>(ids);
        var all = await GetAllAsync(cancellationToken);
        return all.Where(s => idSet.Contains(s.Id)).ToDictionary(s => s.Id);
    }
    async Task<IReadOnlyList<DraftSession>> GetByPlayerAsync(
        Guid playerId,
        IReadOnlyCollection<string>? externalUserIds = null,
        CancellationToken cancellationToken = default)
    {
        return await GetAllAsync(cancellationToken);
    }
    Task AddAsync(DraftSession session, CancellationToken cancellationToken = default);
    Task UpdateAsync(DraftSession session, CancellationToken cancellationToken = default);
    Task DeleteAsync(DraftSession session, CancellationToken cancellationToken = default);
}
