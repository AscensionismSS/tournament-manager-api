using MediatR;
using Tournaments.Contracts.Players;

namespace Tournaments.Application.Features.Players.GetPlayerStats;

public record GetPlayerStatsQuery(
    Guid PlayerId,
    PlayerProfileSummaryDto Profile,
    Guid? TournamentId = null
) : IRequest<PlayerStatsDto>;
