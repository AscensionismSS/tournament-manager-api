using Tournaments.Domain.Entities;

namespace Tournaments.Domain.Repositories;

public interface IMatchSeriesRepository
{
    Task<MatchSeries?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<MatchSeries>> GetByTournamentIdAsync(Guid tournamentId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<MatchSeries>> GetAllAsync(CancellationToken cancellationToken = default);
    async Task<IReadOnlyList<MatchSeries>> GetByTournamentIdsAsync(
        IReadOnlyCollection<Guid> tournamentIds,
        CancellationToken cancellationToken = default)
    {
        if (tournamentIds.Count == 0)
            return Array.Empty<MatchSeries>();

        var idSet = tournamentIds as IReadOnlySet<Guid> ?? new HashSet<Guid>(tournamentIds);
        var all = await GetAllAsync(cancellationToken);
        return all.Where(s => idSet.Contains(s.TournamentId)).ToList();
    }
    Task AddAsync(MatchSeries series, CancellationToken cancellationToken = default);
    Task AddRangeAsync(IEnumerable<MatchSeries> seriesList, CancellationToken cancellationToken = default);
    Task UpdateAsync(MatchSeries series, CancellationToken cancellationToken = default);
    Task RemoveRangeAsync(IEnumerable<MatchSeries> seriesList, CancellationToken cancellationToken = default);
}
