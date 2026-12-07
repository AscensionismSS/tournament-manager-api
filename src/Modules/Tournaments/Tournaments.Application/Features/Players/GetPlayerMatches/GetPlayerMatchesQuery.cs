using MediatR;
using Tournaments.Contracts.Players;

namespace Tournaments.Application.Features.Players.GetPlayerMatches;

public record GetPlayerMatchesQuery(
    Guid PlayerId,
    string? SteamId,
    Guid? TournamentId = null,
    int? HeroId = null,
    string? Result = null,
    bool IncludeWalkovers = false,
    bool IncludeManual = false,
    int Page = 1,
    int PageSize = 15
) : IRequest<PlayerMatchesPageDto>;
