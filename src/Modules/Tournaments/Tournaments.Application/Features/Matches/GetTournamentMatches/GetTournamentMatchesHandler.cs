using MediatR;
using Tournaments.Application.Features.Matches;
using Tournaments.Contracts.Matches;
using Tournaments.Domain.Repositories;

namespace Tournaments.Application.Features.Matches.GetTournamentMatches;

public class GetTournamentMatchesHandler : IRequestHandler<GetTournamentMatchesQuery, IReadOnlyList<MatchSeriesSummaryDto>>
{
    private readonly IMatchSeriesRepository _matchRepository;
    private readonly ITournamentRepository? _tournamentRepository;

    public GetTournamentMatchesHandler(
        IMatchSeriesRepository matchRepository,
        ITournamentRepository? tournamentRepository = null)
    {
        _matchRepository = matchRepository;
        _tournamentRepository = tournamentRepository;
    }

    public async Task<IReadOnlyList<MatchSeriesSummaryDto>> Handle(
        GetTournamentMatchesQuery request,
        CancellationToken cancellationToken)
    {
        var matches = await _matchRepository.GetByTournamentIdAsync(request.TournamentId, cancellationToken);
        return matches.Select(m => m.ToSummaryDto()).ToList();
    }
}
