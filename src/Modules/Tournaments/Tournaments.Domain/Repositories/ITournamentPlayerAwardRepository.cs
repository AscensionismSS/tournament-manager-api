using Tournaments.Domain.Entities;

namespace Tournaments.Domain.Repositories;

public interface ITournamentPlayerAwardRepository
{
    Task<IReadOnlyList<TournamentPlayerAward>> GetByTournamentIdAsync(Guid tournamentId, CancellationToken ct = default);
    Task<IReadOnlyList<TournamentPlayerAward>> GetByPlayerAsync(Guid playerId, IReadOnlyCollection<string> candidateExternalIds, CancellationToken ct = default);
    Task<bool> ExistsForTournamentAsync(Guid tournamentId, CancellationToken ct = default);
    Task AddRangeAsync(IReadOnlyCollection<TournamentPlayerAward> awards, CancellationToken ct = default);
}
