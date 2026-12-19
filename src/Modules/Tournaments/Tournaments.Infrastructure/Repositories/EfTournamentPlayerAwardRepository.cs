using Microsoft.EntityFrameworkCore;
using Tournaments.Domain.Entities;
using Tournaments.Domain.Repositories;
using Tournaments.Infrastructure.Persistence;

namespace Tournaments.Infrastructure.Repositories;

public class EfTournamentPlayerAwardRepository : ITournamentPlayerAwardRepository
{
    private readonly TournamentDbContext _dbContext;

    public EfTournamentPlayerAwardRepository(TournamentDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<IReadOnlyList<TournamentPlayerAward>> GetByTournamentIdAsync(Guid tournamentId, CancellationToken ct = default)
    {
        return await _dbContext.TournamentPlayerAwards
            .AsNoTracking()
            .Where(a => a.TournamentId == tournamentId)
            .OrderBy(a => a.AwardCode)
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<TournamentPlayerAward>> GetByPlayerAsync(
        Guid playerId,
        IReadOnlyCollection<string> candidateExternalIds,
        CancellationToken ct = default)
    {
        var extIds = candidateExternalIds
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        return await _dbContext.TournamentPlayerAwards
            .AsNoTracking()
            .Where(a => a.DraftPlayerId == playerId
                || (a.ExternalUserId != null && extIds.Contains(a.ExternalUserId)))
            .OrderByDescending(a => a.AwardedAtUtc)
            .ToListAsync(ct);
    }

    public async Task<bool> ExistsForTournamentAsync(Guid tournamentId, CancellationToken ct = default)
    {
        return await _dbContext.TournamentPlayerAwards
            .AsNoTracking()
            .AnyAsync(a => a.TournamentId == tournamentId, ct);
    }

    public async Task AddRangeAsync(IReadOnlyCollection<TournamentPlayerAward> awards, CancellationToken ct = default)
    {
        if (awards.Count == 0)
            return;

        await _dbContext.TournamentPlayerAwards.AddRangeAsync(awards, ct);
        await _dbContext.SaveChangesAsync(ct);
    }
}
