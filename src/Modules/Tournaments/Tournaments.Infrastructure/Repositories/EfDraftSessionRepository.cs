using Microsoft.EntityFrameworkCore;
using Tournaments.Domain.Entities;
using Tournaments.Domain.Repositories;
using Tournaments.Infrastructure.Persistence;

namespace Tournaments.Infrastructure.Repositories;

public class EfDraftSessionRepository : IDraftSessionRepository
{
    private readonly TournamentDbContext _dbContext;

    public EfDraftSessionRepository(TournamentDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<DraftSession?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        return await _dbContext.DraftSessions
            .Include(s => s.Teams)
            .FirstOrDefaultAsync(s => s.Id == id, cancellationToken);
    }

    public async Task<DraftSession?> GetByTournamentIdAsync(Guid tournamentId, CancellationToken cancellationToken = default)
    {
        return await _dbContext.DraftSessions
            .Include(s => s.Teams)
            .FirstOrDefaultAsync(s => s.TournamentId == tournamentId, cancellationToken);
    }

    public async Task<IReadOnlyList<DraftSession>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        return await _dbContext.DraftSessions
            .AsNoTracking()
            .Include(s => s.Teams)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyDictionary<Guid, DraftSession>> GetByIdsAsync(
        IReadOnlyCollection<Guid> ids,
        CancellationToken cancellationToken = default)
    {
        if (ids.Count == 0)
            return new Dictionary<Guid, DraftSession>();

        var sessions = await _dbContext.DraftSessions
            .AsNoTracking()
            .Include(s => s.Teams)
            .Where(s => ids.Contains(s.Id))
            .ToListAsync(cancellationToken);

        return sessions.ToDictionary(s => s.Id);
    }

    public async Task<IReadOnlyList<DraftSession>> GetByPlayerAsync(
        Guid playerId,
        IReadOnlyCollection<string>? externalUserIds = null,
        CancellationToken cancellationToken = default)
    {
        var extIds = externalUserIds?
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct(StringComparer.Ordinal)
            .ToList() ?? [];

        return await _dbContext.DraftSessions
            .AsNoTracking()
            .Include(s => s.Teams)
            .Where(s => s.Teams.Any(t =>
                t.Starters.Any(p => p.Id == playerId || (extIds.Count > 0 && p.ExternalUserId != null && extIds.Contains(p.ExternalUserId))) ||
                t.Reserves.Any(p => p.Id == playerId || (extIds.Count > 0 && p.ExternalUserId != null && extIds.Contains(p.ExternalUserId)))))
            .ToListAsync(cancellationToken);
    }

    public async Task AddAsync(DraftSession session, CancellationToken cancellationToken = default)
    {
        await _dbContext.DraftSessions.AddAsync(session, cancellationToken);
        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateAsync(DraftSession session, CancellationToken cancellationToken = default)
    {
        var entry = _dbContext.Entry(session);
        if (entry.State == EntityState.Detached)
        {
            _dbContext.DraftSessions.Attach(session);
            entry.State = EntityState.Modified;
        }

        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task DeleteAsync(DraftSession session, CancellationToken cancellationToken = default)
    {
        _dbContext.DraftSessions.Remove(session);
        await _dbContext.SaveChangesAsync(cancellationToken);
    }
}
