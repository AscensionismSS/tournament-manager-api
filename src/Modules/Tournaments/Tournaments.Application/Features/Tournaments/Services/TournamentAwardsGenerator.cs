using System.Globalization;
using Tournaments.Domain.Entities;
using Tournaments.Domain.Enums;
using Tournaments.Domain.Repositories;

namespace Tournaments.Application.Features.Tournaments.Services;

public interface ITournamentAwardsGenerator
{
    Task GenerateForCompletedTournamentAsync(Tournament tournament, CancellationToken ct = default);
}

public sealed class TournamentAwardsGenerator : ITournamentAwardsGenerator
{
    private readonly IDraftSessionRepository _draftSessionRepository;
    private readonly IMatchSeriesRepository _matchSeriesRepository;
    private readonly ITournamentPlayerAwardRepository _awardRepository;

    private sealed record AwardDefinition(
        string Code,
        string Title,
        string Description,
        Func<PlayerGameStats, double> Selector,
        Func<double, string> Formatter);

    private static readonly IReadOnlyList<AwardDefinition> Definitions =
    [
        new(
            "HighestHeroDamage",
            "Maior Dano a Heróis",
            "Maior dano causado a heróis inimigos em uma partida desta edição.",
            s => s.HeroDamage,
            v => ((long)Math.Round(v)).ToString("N0", CultureInfo.InvariantCulture)),
        new(
            "HighestGpm",
            "Maior GPM",
            "Maior Ouro por Minuto (GPM) alcançado em uma partida desta edição.",
            s => s.GoldPerMinute,
            v => ((long)Math.Round(v)).ToString("N0", CultureInfo.InvariantCulture)),
        new(
            "HighestKda",
            "Melhor KDA",
            "Maior índice KDA em uma única partida desta edição.",
            s => ComputeKda(s),
            v => v.ToString("0.00", CultureInfo.InvariantCulture)),
        new(
            "MostKills",
            "Mais Kills",
            "Maior número de eliminações em uma única partida desta edição.",
            s => s.Kills,
            v => ((long)Math.Round(v)).ToString("N0", CultureInfo.InvariantCulture)),
        new(
            "MostAssists",
            "Mais Assists",
            "Maior número de assistências em uma única partida desta edição.",
            s => s.Assists,
            v => ((long)Math.Round(v)).ToString("N0", CultureInfo.InvariantCulture)),
        new(
            "HighestTowerDamage",
            "Demolidor de Torres",
            "Maior dano causado a estruturas em uma única partida desta edição.",
            s => s.TowerDamage,
            v => ((long)Math.Round(v)).ToString("N0", CultureInfo.InvariantCulture)),
        new(
            "MostWardsPlaced",
            "Visão Total",
            "Maior quantidade de wards posicionadas em uma partida desta edição.",
            s => s.WardsPlaced,
            v => ((long)Math.Round(v)).ToString("N0", CultureInfo.InvariantCulture)),
        new(
            "HighestHeroHealing",
            "Médico de Campo",
            "Maior cura em aliados realizada em uma partida desta edição.",
            s => s.HeroHealing,
            v => ((long)Math.Round(v)).ToString("N0", CultureInfo.InvariantCulture))
    ];

    public TournamentAwardsGenerator(
        IDraftSessionRepository draftSessionRepository,
        IMatchSeriesRepository matchSeriesRepository,
        ITournamentPlayerAwardRepository awardRepository)
    {
        _draftSessionRepository = draftSessionRepository;
        _matchSeriesRepository = matchSeriesRepository;
        _awardRepository = awardRepository;
    }

    public async Task GenerateForCompletedTournamentAsync(Tournament tournament, CancellationToken ct = default)
    {
        if (tournament.Status != TournamentStatus.Completed)
            return;

        if (await _awardRepository.ExistsForTournamentAsync(tournament.Id, ct))
            return;

        var draftSession = await _draftSessionRepository.GetByTournamentIdAsync(tournament.Id, ct);
        var seriesList = await _matchSeriesRepository.GetByTournamentIdAsync(tournament.Id, ct);

        if (seriesList.Count == 0)
            return;

        var playerLookup = BuildPlayerLookup(draftSession);
        var teamNames = BuildTeamNameLookup(tournament, draftSession, seriesList);
        var candidates = CollectReplayCandidates(seriesList);

        if (candidates.Count == 0)
            return;

        var awardedAtUtc = tournament.EndDateUtc ?? DateTime.UtcNow;
        var awards = new List<TournamentPlayerAward>(Definitions.Count);

        foreach (var def in Definitions)
        {
            var winner = candidates
                .Select(c => new
                {
                    Candidate = c,
                    Score = def.Selector(c.Stats),
                    Kda = ComputeKda(c.Stats)
                })
                .Where(x => x.Score > 0)
                .OrderByDescending(x => x.Score)
                .ThenByDescending(x => x.Candidate.IsWin)
                .ThenByDescending(x => x.Kda)
                .ThenBy(x => x.Candidate.Stats.Deaths)
                .ThenBy(x => x.Candidate.SeriesId)
                .ThenBy(x => x.Candidate.GameNumber)
                .FirstOrDefault();

            if (winner is null)
                continue;

            var stats = winner.Candidate.Stats;
            playerLookup.TryGetValue(stats.PlayerId, out var draftPlayer);

            var teamId = stats.TeamId != Guid.Empty ? stats.TeamId : winner.Candidate.TeamId;
            var teamName = teamNames.TryGetValue(teamId, out var resolvedTeamName)
                ? resolvedTeamName
                : "Equipe";

            var playerName = draftPlayer?.Name
                ?? stats.PlayerName
                ?? stats.SteamName
                ?? "Jogador";

            awards.Add(TournamentPlayerAward.Create(
                tournament.Id,
                tournament.Name,
                tournament.BannerUrl,
                teamId,
                teamName,
                stats.PlayerId,
                draftPlayer?.ExternalUserId,
                playerName,
                def.Code,
                "EditionBest",
                def.Title,
                def.Description,
                Math.Round(winner.Score, 2),
                def.Formatter(winner.Score),
                stats.HeroId,
                stats.HeroName,
                winner.Candidate.SeriesId,
                winner.Candidate.GameNumber,
                awardedAtUtc));
        }

        await _awardRepository.AddRangeAsync(awards, ct);
    }

    private sealed record ReplayCandidate(
        Guid SeriesId,
        int GameNumber,
        Guid TeamId,
        bool IsWin,
        PlayerGameStats Stats);

    private static List<ReplayCandidate> CollectReplayCandidates(IReadOnlyList<MatchSeries> seriesList)
    {
        var list = new List<ReplayCandidate>();

        foreach (var series in seriesList)
        {
            foreach (var game in series.Games)
            {
                if (game.IsWalkover || game.ResultSource != ResultSource.ReplayParser || game.PlayerStats.Count == 0)
                    continue;

                foreach (var stat in game.PlayerStats)
                {
                    if (stat.PlayerId == Guid.Empty)
                        continue;

                    var effectiveTeamId = stat.TeamId != Guid.Empty
                        ? stat.TeamId
                        : Guid.Empty;
                    bool isWin = effectiveTeamId != Guid.Empty && game.WinnerTeamId == effectiveTeamId;

                    list.Add(new ReplayCandidate(
                        series.Id,
                        game.GameNumber,
                        effectiveTeamId,
                        isWin,
                        stat));
                }
            }
        }

        return list;
    }

    private static Dictionary<Guid, DraftPlayer> BuildPlayerLookup(DraftSession? draftSession)
    {
        var map = new Dictionary<Guid, DraftPlayer>();
        if (draftSession is null)
            return map;

        foreach (var p in draftSession.PlayerPool)
            map[p.Id] = p;

        foreach (var team in draftSession.Teams)
        {
            foreach (var p in team.Starters)
                map[p.Id] = p;
            foreach (var p in team.Reserves)
                map[p.Id] = p;
        }

        return map;
    }

    private static Dictionary<Guid, string> BuildTeamNameLookup(
        Tournament tournament,
        DraftSession? draftSession,
        IReadOnlyList<MatchSeries> seriesList)
    {
        var map = new Dictionary<Guid, string>();

        foreach (var t in tournament.Teams)
            map[t.Id] = t.Name;

        if (draftSession is not null)
        {
            foreach (var t in draftSession.Teams)
                map[t.Id] = t.Name;
        }

        foreach (var s in seriesList)
        {
            if (s.TeamAId.HasValue && !string.IsNullOrWhiteSpace(s.TeamAName))
                map.TryAdd(s.TeamAId.Value, s.TeamAName);
            if (s.TeamBId.HasValue && !string.IsNullOrWhiteSpace(s.TeamBName))
                map.TryAdd(s.TeamBId.Value, s.TeamBName);
        }

        return map;
    }

    private static double ComputeKda(PlayerGameStats s)
    {
        double ka = s.Kills + s.Assists;
        return s.Deaths > 0 ? Math.Round(ka / s.Deaths, 2) : ka;
    }
}
