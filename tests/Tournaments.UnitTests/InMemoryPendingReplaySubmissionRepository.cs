using Tournaments.Domain.Entities;
using Tournaments.Domain.Enums;
using Tournaments.Domain.Repositories;

namespace Tournaments.UnitTests;

public class InMemoryPendingReplaySubmissionRepository : IPendingReplaySubmissionRepository
{
    private readonly List<PendingReplaySubmission> _items = [];

    public Task<PendingReplaySubmission?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
        => Task.FromResult(_items.FirstOrDefault(x => x.Id == id));

    public Task<PendingReplaySubmission?> GetPendingBySeriesAndGameAsync(Guid matchSeriesId, int gameNumber, CancellationToken cancellationToken = default)
        => Task.FromResult(_items.FirstOrDefault(x => x.MatchSeriesId == matchSeriesId && x.GameNumber == gameNumber && x.Status == PendingSubmissionStatus.Pending));

    public Task<PendingReplaySubmission?> GetPendingByDotaMatchIdAsync(Guid tournamentId, long dotaMatchId, CancellationToken cancellationToken = default)
        => Task.FromResult(_items.FirstOrDefault(x => x.TournamentId == tournamentId && x.DotaMatchId == dotaMatchId && x.Status == PendingSubmissionStatus.Pending));

    public Task<IReadOnlyList<PendingReplaySubmission>> GetPendingByTournamentIdAsync(Guid tournamentId, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<PendingReplaySubmission>>(_items.Where(x => x.TournamentId == tournamentId && x.Status == PendingSubmissionStatus.Pending).ToList());

    public Task<bool> HasPendingForSeriesAsync(Guid matchSeriesId, CancellationToken cancellationToken = default)
        => Task.FromResult(_items.Any(x => x.MatchSeriesId == matchSeriesId && x.Status == PendingSubmissionStatus.Pending));

    public Task<bool> HasPendingForTournamentAsync(Guid tournamentId, CancellationToken cancellationToken = default)
        => Task.FromResult(_items.Any(x => x.TournamentId == tournamentId && x.Status == PendingSubmissionStatus.Pending));

    public Task<IReadOnlyList<PendingReplaySubmission>> ListAsync(Guid? tournamentId, PendingSubmissionStatus? status, CancellationToken cancellationToken = default)
    {
        var q = _items.AsEnumerable();
        if (tournamentId.HasValue) q = q.Where(x => x.TournamentId == tournamentId.Value);
        if (status.HasValue) q = q.Where(x => x.Status == status.Value);
        return Task.FromResult<IReadOnlyList<PendingReplaySubmission>>(q.OrderByDescending(x => x.SubmittedAtUtc).ToList());
    }

    public Task AddAsync(PendingReplaySubmission submission, CancellationToken cancellationToken = default)
    {
        _items.Add(submission);
        return Task.CompletedTask;
    }

    public Task UpdateAsync(PendingReplaySubmission submission, CancellationToken cancellationToken = default)
        => Task.CompletedTask;
}
