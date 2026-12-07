using MediatR;
using Tournaments.Contracts.Matches;

namespace Tournaments.Application.Features.Matches.GetTournamentMatches;

public record GetTournamentMatchesQuery(Guid TournamentId) : IRequest<IReadOnlyList<MatchSeriesSummaryDto>>;
