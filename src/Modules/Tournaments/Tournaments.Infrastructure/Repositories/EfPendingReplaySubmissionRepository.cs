using Microsoft.EntityFrameworkCore;
using Tournaments.Domain.Entities;
using Tournaments.Domain.Enums;
using Tournaments.Domain.Repositories;
using Tournaments.Infrastructure.Persistence;

namespace Tournaments.Infrastructure.Repositories;

public class EfPendingReplaySubmissionRepository : IPendingReplaySubmissionRepository
{
    private readonly TournamentDbContext _dbContext;

    public EfPendingReplaySubmissionRepository(TournamentDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<PendingReplaySubmission?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        return await _dbContext.PendingReplaySubmissions
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
    }

    public async Task<PendingReplaySubmission?> GetPendingBySeriesAndGameAsync(
        Guid matchSeriesId,
        int gameNumber,
        CancellationToken cancellationToken = default)
    {
        return await _dbContext.PendingReplaySubmissions
            .FirstOrDefaultAsync(
                x => x.MatchSeriesId == matchSeriesId &&
                     x.GameNumber == gameNumber &&
                     x.Status == PendingSubmissionStatus.Pending,
                cancellationToken);
    }

    public async Task<PendingReplaySubmission?> GetPendingByDotaMatchIdAsync(
        Guid tournamentId,
        long dotaMatchId,
        CancellationToken cancellationToken = default)
    {
        return await _dbContext.PendingReplaySubmissions
            .FirstOrDefaultAsync(
                x => x.TournamentId == tournamentId &&
                     x.DotaMatchId == dotaMatchId &&
                     x.Status == PendingSubmissionStatus.Pending,
                cancellationToken);
    }

    public async Task<IReadOnlyList<PendingReplaySubmission>> GetPendingByTournamentIdAsync(
        Guid tournamentId,
        CancellationToken cancellationToken = default)
    {
        return await _dbContext.PendingReplaySubmissions
            .AsNoTracking()
            .Where(x => x.TournamentId == tournamentId && x.Status == PendingSubmissionStatus.Pending)
            .OrderByDescending(x => x.SubmittedAtUtc)
            .ToListAsync(cancellationToken);
    }

    public async Task<bool> HasPendingForSeriesAsync(Guid matchSeriesId, CancellationToken cancellationToken = default)
    {
        return await _dbContext.PendingReplaySubmissions
            .AnyAsync(
                x => x.MatchSeriesId == matchSeriesId && x.Status == PendingSubmissionStatus.Pending,
                cancellationToken);
    }

    public async Task<bool> HasPendingForTournamentAsync(Guid tournamentId, CancellationToken cancellationToken = default)
    {
        return await _dbContext.PendingReplaySubmissions
            .AnyAsync(
                x => x.TournamentId == tournamentId && x.Status == PendingSubmissionStatus.Pending,
                cancellationToken);
    }

    public async Task<IReadOnlyList<PendingReplaySubmission>> ListAsync(
        Guid? tournamentId,
        PendingSubmissionStatus? status,
        CancellationToken cancellationToken = default)
    {
        var query = _dbContext.PendingReplaySubmissions.AsNoTracking().AsQueryable();

        if (tournamentId.HasValue)
            query = query.Where(x => x.TournamentId == tournamentId.Value);

        if (status.HasValue)
            query = query.Where(x => x.Status == status.Value);

        return await query
            .OrderByDescending(x => x.SubmittedAtUtc)
            .ToListAsync(cancellationToken);
    }

    public async Task AddAsync(PendingReplaySubmission submission, CancellationToken cancellationToken = default)
    {
        await _dbContext.PendingReplaySubmissions.AddAsync(submission, cancellationToken);
        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateAsync(PendingReplaySubmission submission, CancellationToken cancellationToken = default)
    {
        var entry = _dbContext.Entry(submission);
        if (entry.State == EntityState.Detached)
        {
            _dbContext.PendingReplaySubmissions.Attach(submission);
            entry.State = EntityState.Modified;
        }

        await _dbContext.SaveChangesAsync(cancellationToken);
    }
}
