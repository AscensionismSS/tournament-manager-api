using MediatR;
using Tournaments.Contracts.Matches;
using Tournaments.Domain.Repositories;

namespace Tournaments.Application.Features.Matches.GetMatchById;

public class GetMatchByIdHandler : IRequestHandler<GetMatchByIdQuery, MatchSeriesDto?>
{
    private readonly IMatchSeriesRepository _matchRepository;
    private readonly ITournamentRepository? _tournamentRepository;
    private readonly IPendingReplaySubmissionRepository? _pendingSubmissionRepository;

    public GetMatchByIdHandler(
        IMatchSeriesRepository matchRepository,
        ITournamentRepository? tournamentRepository = null,
        IPendingReplaySubmissionRepository? pendingSubmissionRepository = null)
    {
        _matchRepository = matchRepository;
        _tournamentRepository = tournamentRepository;
        _pendingSubmissionRepository = pendingSubmissionRepository;
    }

    public async Task<MatchSeriesDto?> Handle(GetMatchByIdQuery request, CancellationToken cancellationToken)
    {
        var series = await _matchRepository.GetByIdAsync(request.Id, cancellationToken);
        if (series is null)
        {
            return null;
        }

        string? tournamentName = null;
        if (_tournamentRepository is not null)
        {
            var tournament = await _tournamentRepository.GetByIdAsync(series.TournamentId, cancellationToken);
            tournamentName = tournament?.Name;
        }

        bool hasPending = _pendingSubmissionRepository is not null &&
            await _pendingSubmissionRepository.HasPendingForSeriesAsync(series.Id, cancellationToken);

        return series.ToDto(tournamentName, hasPending);
    }
}
