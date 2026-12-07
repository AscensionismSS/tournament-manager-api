using Tournaments.Domain.Entities;

namespace Tournaments.Domain.Repositories;

public interface ITournamentRepository
{
    Task<Tournament?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Tournament>> GetAllAsync(CancellationToken cancellationToken = default);
    async Task<IReadOnlyList<Tournament>> GetByIdsAsync(
        IReadOnlyCollection<Guid> ids,
        CancellationToken cancellationToken = default)
    {
        if (ids.Count == 0)
            return Array.Empty<Tournament>();

        var idSet = ids as IReadOnlySet<Guid> ?? new HashSet<Guid>(ids);
        var all = await GetAllAsync(cancellationToken);
        return all.Where(t => idSet.Contains(t.Id)).ToList();
    }
    Task AddAsync(Tournament tournament, CancellationToken cancellationToken = default);
    Task UpdateAsync(Tournament tournament, CancellationToken cancellationToken = default);
    Task DeleteAsync(Tournament tournament, CancellationToken cancellationToken = default);
}
