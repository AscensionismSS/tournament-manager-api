using MediatR;
using Tournaments.Contracts.Players;

namespace Tournaments.Application.Features.Players.GetPlayerTitles;

public record GetPlayerTitlesQuery(
    Guid PlayerId,
    string? SteamId
) : IRequest<PlayerTitlesDto>;
