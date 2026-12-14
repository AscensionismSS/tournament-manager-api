using MediatR;
using Tournaments.Application.Features.Matches;
using Tournaments.Contracts.Matches;
using Tournaments.Domain.Repositories;

namespace Tournaments.Application.Features.Matches.GetTournamentMatches;

public class GetTournamentMatchesHandler : IRequestHandler<GetTournamentMatchesQuery, IReadOnlyList<MatchSeriesSummaryDto>>
{
    private readonly IMatchSeriesRepository _matchRepository;
    private readonly ITournamentRepository? _tournamentRepository;
    private readonly IPendingReplaySubmissionRepository? _pendingSubmissionRepository;

    public GetTournamentMatchesHandler(
        IMatchSeriesRepository matchRepository,
        ITournamentRepository? tournamentRepository = null,
        IPendingReplaySubmissionRepository? pendingSubmissionRepository = null)
    {
        _matchRepository = matchRepository;
        _tournamentRepository = tournamentRepository;
        _pendingSubmissionRepository = pendingSubmissionRepository;
    }

    public async Task<IReadOnlyList<MatchSeriesSummaryDto>> Handle(
        GetTournamentMatchesQuery request,
        CancellationToken cancellationToken)
    {
        var matches = await _matchRepository.GetByTournamentIdAsync(request.TournamentId, cancellationToken);
        HashSet<Guid> pendingSeriesIds = [];
        if (_pendingSubmissionRepository is not null)
        {
            var pending = await _pendingSubmissionRepository.GetPendingByTournamentIdAsync(request.TournamentId, cancellationToken);
            pendingSeriesIds = pending.Select(p => p.MatchSeriesId).ToHashSet();
        }

        return matches.Select(m => m.ToSummaryDto(pendingSeriesIds.Contains(m.Id))).ToList();
    }
}
