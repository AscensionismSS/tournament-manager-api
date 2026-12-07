using Tournaments.Contracts.Players;

namespace Tournaments.Application.Features.Players.Services;

public interface IPlayerStatsAggregator
{
    PlayerOverviewSummaryDto AggregateSummary(
        IReadOnlyList<PlayerGameEntry> games,
        IReadOnlyList<PlayerTournamentParticipation> participations);

    IReadOnlyList<PlayerHeroPoolItemDto> AggregateHeroPool(IReadOnlyList<PlayerGameEntry> games);

    PlayerPersonalRecordsDto AggregatePersonalRecords(IReadOnlyList<PlayerGameEntry> games);
}
