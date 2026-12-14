using Tournaments.Domain.Entities;
using Tournaments.Domain.Enums;

namespace Tournaments.Domain.Repositories;

public interface IPendingReplaySubmissionRepository
{
    Task<PendingReplaySubmission?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<PendingReplaySubmission?> GetPendingBySeriesAndGameAsync(Guid matchSeriesId, int gameNumber, CancellationToken cancellationToken = default);
    Task<PendingReplaySubmission?> GetPendingByDotaMatchIdAsync(Guid tournamentId, long dotaMatchId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<PendingReplaySubmission>> GetPendingByTournamentIdAsync(Guid tournamentId, CancellationToken cancellationToken = default);
    Task<bool> HasPendingForSeriesAsync(Guid matchSeriesId, CancellationToken cancellationToken = default);
    Task<bool> HasPendingForTournamentAsync(Guid tournamentId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<PendingReplaySubmission>> ListAsync(Guid? tournamentId, PendingSubmissionStatus? status, CancellationToken cancellationToken = default);
    Task AddAsync(PendingReplaySubmission submission, CancellationToken cancellationToken = default);
    Task UpdateAsync(PendingReplaySubmission submission, CancellationToken cancellationToken = default);
}
