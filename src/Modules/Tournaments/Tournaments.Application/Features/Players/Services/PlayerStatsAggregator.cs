using Tournaments.Contracts.Players;
using Tournaments.Domain.Enums;

namespace Tournaments.Application.Features.Players.Services;

public sealed class PlayerStatsAggregator : IPlayerStatsAggregator
{
    public PlayerOverviewSummaryDto AggregateSummary(
        IReadOnlyList<PlayerGameEntry> games,
        IReadOnlyList<PlayerTournamentParticipation> participations)
    {
        int totalGames = games.Count;
        int wins = games.Count(g => g.IsWin);
        int losses = totalGames - wins;
        double winRate = totalGames > 0 ? Math.Round((double)wins / totalGames * 100.0, 1) : 0.0;

        var replayGames = games
            .Where(g => g.Game.ResultSource == ResultSource.ReplayParser && g.Stats is not null)
            .ToList();

        double totalKillsAndAssists = replayGames.Sum(g => g.Stats!.Kills + g.Stats.Assists);
        double totalDeaths = replayGames.Sum(g => g.Stats!.Deaths);
        double avgKda = replayGames.Count > 0
            ? Math.Round(totalDeaths > 0 ? totalKillsAndAssists / totalDeaths : totalKillsAndAssists, 2)
            : 0;

        int tournamentsPlayed = participations.Select(p => p.Tournament.Id).Distinct().Count();
        int titlesWon = participations.Count(p => p.Placement == "Champion");

        return new PlayerOverviewSummaryDto(
            totalGames,
            wins,
            losses,
            winRate,
            avgKda,
            tournamentsPlayed,
            titlesWon);
    }

    public IReadOnlyList<PlayerHeroPoolItemDto> AggregateHeroPool(IReadOnlyList<PlayerGameEntry> games)
    {
        return games
            .Where(g => g.Game.ResultSource == ResultSource.ReplayParser && g.Stats is not null && g.Stats.HeroId > 0)
            .GroupBy(g => g.Stats!.HeroId)
            .Select(group =>
            {
                var list = group.ToList();
                int count = list.Count;
                int wins = list.Count(x => x.IsWin);
                int losses = count - wins;
                double winRate = Math.Round((double)wins / count * 100.0, 1);

                double sumK = list.Sum(x => x.Stats!.Kills);
                double sumD = list.Sum(x => x.Stats!.Deaths);
                double sumA = list.Sum(x => x.Stats!.Assists);
                double kda = Math.Round(sumD > 0 ? (sumK + sumA) / sumD : (sumK + sumA), 2);

                return new PlayerHeroPoolItemDto(
                    group.Key,
                    list.Select(x => x.Stats!.HeroName).FirstOrDefault(n => !string.IsNullOrWhiteSpace(n)),
                    count,
                    wins,
                    losses,
                    winRate,
                    Math.Round(sumK / count, 1),
                    Math.Round(sumD / count, 1),
                    Math.Round(sumA / count, 1),
                    kda,
                    Math.Round(list.Average(x => x.Stats!.GoldPerMinute), 0),
                    Math.Round(list.Average(x => x.Stats!.ExperiencePerMinute), 0),
                    Math.Round(list.Average(x => (double)x.Stats!.HeroDamage), 0));
            })
            .OrderByDescending(h => h.Games)
            .ThenByDescending(h => h.WinRate)
            .ToList();
    }

    public PlayerPersonalRecordsDto AggregatePersonalRecords(IReadOnlyList<PlayerGameEntry> games)
    {
        var replayGames = games
            .Where(g => g.Game.ResultSource == ResultSource.ReplayParser && g.Stats is not null)
            .ToList();

        if (replayGames.Count == 0)
        {
            return new PlayerPersonalRecordsDto(null, null, null, null, null, null, null, null);
        }

        return new PlayerPersonalRecordsDto(
            PickMax(replayGames, g => g.Stats!.Kills),
            PickMax(replayGames, g => g.Stats!.Assists),
            PickMax(replayGames, g => g.Stats!.GoldPerMinute),
            PickMax(replayGames, g => g.Stats!.ExperiencePerMinute),
            PickMax(replayGames, g => g.Stats!.HeroDamage),
            PickMax(replayGames, g => g.Stats!.TowerDamage),
            PickMax(replayGames, g => g.Stats!.HeroHealing),
            PickMax(replayGames, g => g.Stats!.WardsPlaced));
    }

    private static PlayerRecordEntryDto? PickMax(
        IEnumerable<PlayerGameEntry> games,
        Func<PlayerGameEntry, long> selector)
    {
        var best = games.OrderByDescending(selector).FirstOrDefault();
        if (best is null || best.Stats is null)
        {
            return null;
        }

        return new PlayerRecordEntryDto(
            selector(best),
            best.Stats.HeroId,
            best.Stats.HeroName,
            best.Tournament.Id,
            best.Tournament.Name,
            best.Series.Id,
            best.Game.GameNumber,
            best.Game.DurationSeconds,
            best.Stats.Kills,
            best.Stats.Deaths,
            best.Stats.Assists);
    }
}
