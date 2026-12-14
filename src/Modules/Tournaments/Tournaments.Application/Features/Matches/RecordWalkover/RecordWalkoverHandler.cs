using BuildingBlocks.Domain;
using MediatR;
using Tournaments.Application.Common.Interfaces;
using Tournaments.Domain.Enums;
using Tournaments.Domain.Repositories;

namespace Tournaments.Application.Features.Matches.RecordWalkover;

public class RecordWalkoverHandler : IRequestHandler<RecordWalkoverCommand>
{
    private readonly IMatchSeriesRepository _matchRepository;
    private readonly ITournamentRepository? _tournamentRepository;
    private readonly IBracketProgressionService? _progressionService;
    private readonly ISystemSecuritySettingsRepository _securitySettingsRepository;
    private readonly IUnitOfWork? _unitOfWork;
    private readonly IPendingReplaySubmissionRepository? _pendingSubmissionRepository;

    public RecordWalkoverHandler(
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

    public RecordWalkoverHandler(
        IMatchSeriesRepository matchRepository,
        IBracketProgressionService progressionService)
        : this(matchRepository, null, progressionService, null, null, null)
    {
    }

    public async Task Handle(RecordWalkoverCommand request, CancellationToken cancellationToken)
    {
        var securitySettings = await _securitySettingsRepository.GetAsync(cancellationToken);
        securitySettings.EnsureResultSubmissionAllowed();

        var series = await _matchRepository.GetByIdAsync(request.MatchSeriesId, cancellationToken)
            ?? throw new DomainException($"Série '{request.MatchSeriesId}' não encontrada.");

        var tournament = _tournamentRepository != null ? await _tournamentRepository.GetByIdAsync(series.TournamentId, cancellationToken) : null;
        MatchResultGuard.EnsureSeriesAndTournamentReadyForResult(series, tournament);

        await MatchResultGuard.ExecuteAtomicAsync(_unitOfWork, async ct =>
        {
            series.RecordWalkover(request.WinnerTeamId);
            await _matchRepository.UpdateAsync(series, ct);

            await MatchResultGuard.SupersedeAllPendingForSeriesAsync(
                _pendingSubmissionRepository,
                series.TournamentId,
                series.Id,
                "Substituído por W.O. registrado pela administração.",
                ct);

            // Se a série foi concluída, avança o vencedor/perdedor para o próximo slot do mata-mata
            if (_progressionService != null)
            {
                await _progressionService.ProgressBracketAsync(series, ct);
            }
        }, cancellationToken);
    }
}
