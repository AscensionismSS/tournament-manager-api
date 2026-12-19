using MediatR;
using Tournaments.Contracts.Tournaments;

namespace Tournaments.Application.Features.Tournaments.GetTournamentAwards;

public record GetTournamentAwardsQuery(Guid TournamentId) : IRequest<TournamentAwardsDto?>;
