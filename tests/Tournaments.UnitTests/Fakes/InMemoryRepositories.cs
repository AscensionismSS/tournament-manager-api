using System.Collections.Concurrent;
using Tournaments.Domain.Entities;
using Tournaments.Domain.Repositories;

namespace Tournaments.Infrastructure.Repositories;

public class InMemoryTournamentRepository : ITournamentRepository
{
    private static readonly ConcurrentDictionary<Guid, Tournament> _storage = new();

    public Task<Tournament?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        _storage.TryGetValue(id, out var tournament);
        return Task.FromResult(tournament);
    }

    public Task<IReadOnlyList<Tournament>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        IReadOnlyList<Tournament> list = _storage.Values.ToList();
        return Task.FromResult(list);
    }

    public Task AddAsync(Tournament tournament, CancellationToken cancellationToken = default)
    {
        _storage[tournament.Id] = tournament;
        return Task.CompletedTask;
    }

    public Task UpdateAsync(Tournament tournament, CancellationToken cancellationToken = default)
    {
        _storage[tournament.Id] = tournament;
        return Task.CompletedTask;
    }

    public Task DeleteAsync(Tournament tournament, CancellationToken cancellationToken = default)
    {
        _storage.TryRemove(tournament.Id, out _);
        return Task.CompletedTask;
    }
}

public class InMemoryDraftSessionRepository : IDraftSessionRepository
{
    private static readonly ConcurrentDictionary<Guid, DraftSession> _storage = new();

    public Task<DraftSession?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        _storage.TryGetValue(id, out var session);
        return Task.FromResult(session);
    }

    public Task<DraftSession?> GetByTournamentIdAsync(Guid tournamentId, CancellationToken cancellationToken = default)
    {
        var session = _storage.Values.FirstOrDefault(s => s.TournamentId == tournamentId);
        return Task.FromResult(session);
    }

    public Task<IReadOnlyList<DraftSession>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        IReadOnlyList<DraftSession> list = _storage.Values.ToList();
        return Task.FromResult(list);
    }

    public Task<IReadOnlyDictionary<Guid, DraftSession>> GetByIdsAsync(
        IReadOnlyCollection<Guid> ids,
        CancellationToken cancellationToken = default)
    {
        var result = new Dictionary<Guid, DraftSession>(ids.Count);
        foreach (var id in ids)
        {
            if (_storage.TryGetValue(id, out var session))
            {
                result[id] = session;
            }
        }
        return Task.FromResult<IReadOnlyDictionary<Guid, DraftSession>>(result);
    }

    public Task AddAsync(DraftSession session, CancellationToken cancellationToken = default)
    {
        _storage[session.Id] = session;
        return Task.CompletedTask;
    }

    public Task UpdateAsync(DraftSession session, CancellationToken cancellationToken = default)
    {
        _storage[session.Id] = session;
        return Task.CompletedTask;
    }

    public Task DeleteAsync(DraftSession session, CancellationToken cancellationToken = default)
    {
        _storage.TryRemove(session.Id, out _);
        return Task.CompletedTask;
    }
}

public class InMemoryMatchSeriesRepository : IMatchSeriesRepository
{
    private static readonly ConcurrentDictionary<Guid, MatchSeries> _storage = new();

    public Task<MatchSeries?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        _storage.TryGetValue(id, out var series);
        return Task.FromResult(series);
    }

    public Task<IReadOnlyList<MatchSeries>> GetByTournamentIdAsync(Guid tournamentId, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<MatchSeries> list = _storage.Values.Where(s => s.TournamentId == tournamentId).ToList();
        return Task.FromResult(list);
    }

    public Task<IReadOnlyList<MatchSeries>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        IReadOnlyList<MatchSeries> list = _storage.Values.ToList();
        return Task.FromResult(list);
    }

    public Task AddAsync(MatchSeries series, CancellationToken cancellationToken = default)
    {
        _storage[series.Id] = series;
        return Task.CompletedTask;
    }

    public Task AddRangeAsync(IEnumerable<MatchSeries> seriesList, CancellationToken cancellationToken = default)
    {
        foreach (var s in seriesList)
        {
            _storage[s.Id] = s;
        }
        return Task.CompletedTask;
    }

    public Task UpdateAsync(MatchSeries series, CancellationToken cancellationToken = default)
    {
        _storage[series.Id] = series;
        return Task.CompletedTask;
    }

    public Task RemoveRangeAsync(IEnumerable<MatchSeries> seriesList, CancellationToken cancellationToken = default)
    {
        foreach (var s in seriesList)
        {
            _storage.TryRemove(s.Id, out _);
        }
        return Task.CompletedTask;
    }
}

public class InMemorySystemSecuritySettingsRepository : ISystemSecuritySettingsRepository
{
    private SystemSecuritySettings _settings;

    public InMemorySystemSecuritySettingsRepository(SystemSecuritySettings? initialSettings = null)
    {
        _settings = initialSettings ?? SystemSecuritySettings.CreateDefault();
    }

    public Task<SystemSecuritySettings> GetAsync(CancellationToken cancellationToken = default)
    {
        return Task.FromResult(_settings);
    }

    public Task UpdateAsync(SystemSecuritySettings settings, CancellationToken cancellationToken = default)
    {
        _settings = settings;
        return Task.CompletedTask;
    }
}

public class InMemoryTournamentPlayerAwardRepository : ITournamentPlayerAwardRepository
{
    private readonly List<TournamentPlayerAward> _awards = [];

    public Task<IReadOnlyList<TournamentPlayerAward>> GetByTournamentIdAsync(Guid tournamentId, CancellationToken ct = default)
    {
        IReadOnlyList<TournamentPlayerAward> result = _awards
            .Where(a => a.TournamentId == tournamentId)
            .OrderBy(a => a.AwardCode)
            .ToList();
        return Task.FromResult(result);
    }

    public Task<IReadOnlyList<TournamentPlayerAward>> GetByPlayerAsync(
        Guid playerId,
        IReadOnlyCollection<string> candidateExternalIds,
        CancellationToken ct = default)
    {
        var extIds = candidateExternalIds.ToHashSet(StringComparer.Ordinal);
        IReadOnlyList<TournamentPlayerAward> result = _awards
            .Where(a => a.DraftPlayerId == playerId || (a.ExternalUserId is not null && extIds.Contains(a.ExternalUserId)))
            .OrderByDescending(a => a.AwardedAtUtc)
            .ToList();
        return Task.FromResult(result);
    }

    public Task<bool> ExistsForTournamentAsync(Guid tournamentId, CancellationToken ct = default) =>
        Task.FromResult(_awards.Any(a => a.TournamentId == tournamentId));

    public Task AddRangeAsync(IReadOnlyCollection<TournamentPlayerAward> awards, CancellationToken ct = default)
    {
        _awards.AddRange(awards);
        return Task.CompletedTask;
    }
}
