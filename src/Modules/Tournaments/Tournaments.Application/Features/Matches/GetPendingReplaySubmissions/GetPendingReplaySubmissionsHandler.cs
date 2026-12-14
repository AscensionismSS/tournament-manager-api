using MediatR;
using Tournaments.Contracts.Matches;
using Tournaments.Domain.Repositories;

namespace Tournaments.Application.Features.Matches.GetPendingReplaySubmissions;

public class GetPendingReplaySubmissionsHandler
    : IRequestHandler<GetPendingReplaySubmissionsQuery, IReadOnlyList<PendingReplaySubmissionDto>>
{
    private readonly IPendingReplaySubmissionRepository _pendingRepository;
    private readonly ITournamentRepository _tournamentRepository;
    private readonly IMatchSeriesRepository _matchRepository;

    public GetPendingReplaySubmissionsHandler(
        IPendingReplaySubmissionRepository pendingRepository,
        ITournamentRepository tournamentRepository,
        IMatchSeriesRepository matchRepository)
    {
        _pendingRepository = pendingRepository;
        _tournamentRepository = tournamentRepository;
        _matchRepository = matchRepository;
    }

    public async Task<IReadOnlyList<PendingReplaySubmissionDto>> Handle(
        GetPendingReplaySubmissionsQuery request,
        CancellationToken cancellationToken)
    {
        var submissions = await _pendingRepository.ListAsync(request.TournamentId, request.Status, cancellationToken);
        if (submissions.Count == 0)
            return [];

        var tournamentIds = submissions.Select(s => s.TournamentId).Distinct().ToList();
        var tournaments = (await _tournamentRepository.GetByIdsAsync(tournamentIds, cancellationToken))
            .ToDictionary(t => t.Id);
        var seriesMap = (await _matchRepository.GetByTournamentIdsAsync(tournamentIds, cancellationToken))
            .ToDictionary(m => m.Id);

        return submissions.Select(s =>
        {
            tournaments.TryGetValue(s.TournamentId, out var tournament);
            seriesMap.TryGetValue(s.MatchSeriesId, out var series);

            return new PendingReplaySubmissionDto(
                s.Id,
                s.TournamentId,
                tournament?.Name ?? "Torneio",
                s.MatchSeriesId,
                series?.SlotCode ?? string.Empty,
                series?.TeamAName,
                series?.TeamBName,
                s.GameNumber,
                s.DotaMatchId,
                s.WinnerTeamId,
                s.WinnerTeamName,
                s.DurationSeconds,
                s.TeamAKills,
                s.TeamBKills,
                s.SubmittedByUserId,
                s.SubmittedAtUtc,
                s.Status.ToString(),
                s.ReviewedByUserId,
                s.ReviewedAtUtc,
                s.RejectionReason);
        }).ToList();
    }
}
