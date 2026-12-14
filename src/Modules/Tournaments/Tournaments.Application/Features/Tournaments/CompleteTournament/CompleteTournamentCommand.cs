using MediatR;
using Tournaments.Contracts.Tournaments;

namespace Tournaments.Application.Features.Tournaments.CompleteTournament;

public record CompleteTournamentCommand(Guid TournamentId) : IRequest<TournamentStatusUpdatedDto>;
