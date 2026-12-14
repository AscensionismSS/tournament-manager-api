using BuildingBlocks.Domain;
using MediatR;
using Tournaments.Application.Common.Interfaces;
using Tournaments.Domain.Entities;
using Tournaments.Domain.Enums;
using Tournaments.Domain.Repositories;

namespace Tournaments.Application.Features.Matches.RecordManualResult;

public class RecordManualResultHandler : IRequestHandler<RecordManualResultCommand>
{
    private readonly IMatchSeriesRepository _matchRepository;
    private readonly ITournamentRepository? _tournamentRepository;
    private readonly IBracketProgressionService? _progressionService;
    private readonly ISystemSecuritySettingsRepository _securitySettingsRepository;
    private readonly IUnitOfWork? _unitOfWork;
    private readonly IPendingReplaySubmissionRepository? _pendingSubmissionRepository;

    public RecordManualResultHandler(
        IMatchSeriesRepository matchRepository,
        ITournamentRepository? tournamentRepository = null,
        IBracketProgressionService? progressionService = null,
        ISystemSecuritySettingsRepository? securitySettingsRepository = null,
        IUnitOfWork? unitOfWork = null,
        IPendingReplaySubmissionRepository? pendingSubmissionRepository = null)
    {
        _matchRepository = matchRepository;
        _tournamentRepository = tournamentRepository;
        _progressionService = progressionService;
        _securitySettingsRepository = securitySettingsRepository ?? new DefaultSystemSecuritySettingsRepository();
        _unitOfWork = unitOfWork;
        _pendingSubmissionRepository = pendingSubmissionRepository;
    }

    public RecordManualResultHandler(
        IMatchSeriesRepository matchRepository,
        IBracketProgressionService progressionService)
        : this(matchRepository, null, progressionService, null, null, null)
    {
    }

    public async Task Handle(RecordManualResultCommand request, CancellationToken cancellationToken)
    {
        var securitySettings = await _securitySettingsRepository.GetAsync(cancellationToken);
        securitySettings.EnsureResultSubmissionAllowed();

        var series = await _matchRepository.GetByIdAsync(request.MatchSeriesId, cancellationToken)
            ?? throw new DomainException($"Série '{request.MatchSeriesId}' não encontrada.");

        var tournament = _tournamentRepository != null ? await _tournamentRepository.GetByIdAsync(series.TournamentId, cancellationToken) : null;
        MatchResultGuard.EnsureSeriesAndTournamentReadyForResult(
            series,
            tournament,
            "Ambas as equipes precisam estar definidas na série antes de registrar um resultado.");

        var existingGame = MatchResultGuard.ResolveExistingOrValidateNewGame(series, request.GameNumber);

        if (request.WinnerTeamId != series.TeamAId && request.WinnerTeamId != series.TeamBId)
        {
            throw new DomainException("O time vencedor do mapa deve ser uma das equipes da série.");
        }

        if (request.FirstPickTeamId.HasValue && request.FirstPickTeamId.Value != Guid.Empty &&
            request.FirstPickTeamId.Value != series.TeamAId && request.FirstPickTeamId.Value != series.TeamBId)
        {
            throw new DomainException("O time do First Pick deve ser uma das equipes da série.");
        }

        var wasCompleted = series.Status == MatchSeriesStatus.Completed;

        if (existingGame != null)
        {
            series.EnsureCanUpdateGameWinner(request.GameNumber!.Value, request.WinnerTeamId);
            MatchGame.ValidateManualMetrics(request.DurationSeconds, request.TeamAKills, request.TeamBKills);
        }

        await MatchResultGuard.ExecuteAtomicAsync(_unitOfWork, async ct =>
        {
            if (existingGame != null)
            {
                if (wasCompleted && _progressionService != null)
                {
                    await _progressionService.UndoProgressionOnlyAsync(series, ct);
                }

                series.UpdateGame(
                    request.GameNumber!.Value,
                    request.WinnerTeamId,
                    request.DurationSeconds,
                    request.TeamAKills,
                    request.TeamBKills,
                    request.FirstPickTeamId,
                    request.TeamABanHeroIds,
                    request.TeamBBanHeroIds,
                    request.DotaMatchId);
            }
            else
            {
                series.RecordGameManual(
                    request.WinnerTeamId,
                    request.DurationSeconds,
                    request.TeamAKills,
                    request.TeamBKills,
                    request.FirstPickTeamId,
                    request.TeamABanHeroIds,
                    request.TeamBBanHeroIds,
                    request.DotaMatchId,
                    request.GameNumber);
            }

            await _matchRepository.UpdateAsync(series, ct);

            var targetGameNumber = request.GameNumber ?? series.Games.Count;
            await MatchResultGuard.SupersedePendingForGameAsync(
                _pendingSubmissionRepository,
                series.Id,
                targetGameNumber,
                "Substituído por resultado manual registrado pela administração.",
                ct);

            if (_progressionService != null)
            {
                await _progressionService.ProgressBracketAsync(series, ct);
            }
        }, cancellationToken);
    }
}
