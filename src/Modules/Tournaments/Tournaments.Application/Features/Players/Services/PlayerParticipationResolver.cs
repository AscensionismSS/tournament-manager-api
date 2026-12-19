using Tournaments.Application.Common.Utilities;
using Tournaments.Domain.Entities;
using Tournaments.Domain.Enums;

namespace Tournaments.Application.Features.Players.Services;

public sealed class PlayerParticipationResolver : IPlayerParticipationResolver
{
    public IReadOnlyList<PlayerTournamentParticipation> ResolveParticipations(
        Guid playerId,
        string? steamId,
        IReadOnlyList<Tournament> tournaments,
        IReadOnlyList<DraftSession> draftSessions,
        IReadOnlyList<MatchSeries> allSeries)
    {
        var sessionsByTournament = draftSessions
            .GroupBy(s => s.TournamentId)
            .ToDictionary(g => g.Key, g => g.First());

        var seriesByTournament = allSeries
            .GroupBy(s => s.TournamentId)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<MatchSeries>)g.ToList());

        var result = new List<PlayerTournamentParticipation>();

        foreach (var tournament in tournaments.OrderByDescending(t => t.CreatedAtUtc))
        {
            if (!sessionsByTournament.TryGetValue(tournament.Id, out var session))
            {
                continue;
            }

            foreach (var team in session.Teams)
            {
                var matchedIds = new HashSet<Guid>();
                string? roleInTeam = null;

                foreach (var starter in team.Starters)
                {
                    if (IsSamePlayer(starter, playerId, steamId))
                    {
                        matchedIds.Add(starter.Id);
                        roleInTeam = team.CaptainId == starter.Id ? "Captain" : "Starter";
                    }
                }

                foreach (var reserve in team.Reserves)
                {
                    if (IsSamePlayer(reserve, playerId, steamId))
                    {
                        matchedIds.Add(reserve.Id);
                        roleInTeam ??= "Reserve";
                    }
                }

                if (matchedIds.Count == 0 || roleInTeam is null)
                {
                    continue;
                }

                // Inclui também o próprio playerId caso tenha sido usado diretamente em PlayerGameStats
                matchedIds.Add(playerId);

                var tournamentSeries = seriesByTournament.TryGetValue(tournament.Id, out var list)
                    ? list
                    : Array.Empty<MatchSeries>();

                var placement = ResolvePlacement(tournament, team.Id, tournamentSeries);

                result.Add(new PlayerTournamentParticipation(
                    tournament,
                    team.Id,
                    team.Name,
                    roleInTeam,
                    placement,
                    matchedIds));
            }
        }

        return result;
    }

    public IReadOnlyList<PlayerGameEntry> ResolvePlayerGames(
        IReadOnlyList<PlayerTournamentParticipation> participations,
        IReadOnlyList<MatchSeries> allSeries,
        Guid? filterTournamentId = null)
    {
        var participationByTournament = participations
            .Where(p => !filterTournamentId.HasValue || p.Tournament.Id == filterTournamentId.Value)
            .GroupBy(p => p.Tournament.Id)
            .ToDictionary(g => g.Key, g => g.ToList());

        if (participationByTournament.Count == 0)
        {
            return Array.Empty<PlayerGameEntry>();
        }

        var entries = new List<PlayerGameEntry>();

        foreach (var series in allSeries)
        {
            if (!participationByTournament.TryGetValue(series.TournamentId, out var tournamentParticipations))
            {
                continue;
            }

            foreach (var participation in tournamentParticipations)
            {
                bool isTeamA = series.TeamAId == participation.TeamId;
                bool isTeamB = series.TeamBId == participation.TeamId;
                if (!isTeamA && !isTeamB)
                {
                    continue;
                }

                var opponentId = isTeamA ? series.TeamBId : series.TeamAId;
                var opponentName = isTeamA ? series.TeamBName : series.TeamAName;

                foreach (var game in series.Games.OrderBy(g => g.GameNumber))
                {
                    PlayerGameStats? matchedStats = null;
                    if (game.ResultSource == ResultSource.ReplayParser && game.PlayerStats.Count > 0)
                    {
                        matchedStats = game.PlayerStats.FirstOrDefault(ps =>
                            participation.MatchedPlayerIds.Contains(ps.PlayerId));

                        // Se foi um jogo com replay mas o jogador (ex: reserva não escalado) não jogou esse mapa, não computa o mapa para ele
                        if (matchedStats is null)
                        {
                            continue;
                        }
                    }
                    else if (string.Equals(participation.RoleInTeam, "Reserve", StringComparison.OrdinalIgnoreCase))
                    {
                        // Em W.O. ou resultado manual sem PlayerStats, reservas não recebem jogos fictícios
                        continue;
                    }

                    bool isWin = game.WinnerTeamId == participation.TeamId;

                    entries.Add(new PlayerGameEntry(
                        participation.Tournament,
                        series,
                        game,
                        participation.TeamId,
                        participation.TeamName,
                        opponentId,
                        opponentName,
                        isTeamA,
                        isWin,
                        matchedStats));
                }
            }
        }

        return entries
            .OrderByDescending(e => e.Tournament.CreatedAtUtc)
            .ThenByDescending(e => e.Series.Round)
            .ThenByDescending(e => e.Game.GameNumber)
            .ToList();
    }

    private static bool IsSamePlayer(DraftPlayer player, Guid targetPlayerId, string? targetSteamId)
    {
        if (player.Id == targetPlayerId)
        {
            return true;
        }

        return !string.IsNullOrWhiteSpace(targetSteamId) &&
               long.TryParse(targetSteamId.Trim(), out var parsedSteamId) &&
               SteamIdConverter.Matches(player.ExternalUserId, parsedSteamId);
    }

    internal static string ResolvePlacement(
        Tournament tournament,
        Guid teamId,
        IReadOnlyList<MatchSeries> tournamentSeries)
    {
        if (tournament.Status != TournamentStatus.Completed)
        {
            return "Participant";
        }

        if (tournament.ChampionId == teamId)
        {
            return "Champion";
        }

        var grandFinal = tournamentSeries.FirstOrDefault(s =>
            s.Status == MatchSeriesStatus.Completed &&
            (string.Equals(s.SlotCode, "GF", StringComparison.OrdinalIgnoreCase) ||
             string.Equals(s.SlotCode, "FINAL", StringComparison.OrdinalIgnoreCase) ||
             string.Equals(s.SlotCode, "F", StringComparison.OrdinalIgnoreCase) ||
             (tournament.ChampionId.HasValue && s.WinnerTeamId == tournament.ChampionId &&
              s.Round == tournamentSeries.Max(x => x.Round))));

        if (grandFinal is not null && grandFinal.LoserTeamId == teamId)
        {
            return "RunnerUp";
        }

        var lowerBracketFinal = tournamentSeries.FirstOrDefault(s =>
            s.Status == MatchSeriesStatus.Completed &&
            (string.Equals(s.SlotCode, "LF", StringComparison.OrdinalIgnoreCase) ||
             string.Equals(s.SlotCode, "LBF", StringComparison.OrdinalIgnoreCase) ||
             string.Equals(s.SlotCode, "LB_FINAL", StringComparison.OrdinalIgnoreCase) ||
             string.Equals(s.SlotCode, "LB-F", StringComparison.OrdinalIgnoreCase)));

        if (lowerBracketFinal is not null)
        {
            return lowerBracketFinal.LoserTeamId == teamId ? "Top3" : "Participant";
        }

        if (tournament.FormatConfig.PlayoffFormat == PlayoffFormat.SingleElimination)
        {
            bool isSemifinalLoser = tournamentSeries.Any(s =>
                s.Status == MatchSeriesStatus.Completed &&
                (string.Equals(s.SlotCode, "SF1", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(s.SlotCode, "SF2", StringComparison.OrdinalIgnoreCase)) &&
                s.LoserTeamId == teamId);

            if (isSemifinalLoser)
            {
                return "Top3";
            }
        }

        return "Participant";
    }
}
