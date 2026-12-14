using BuildingBlocks.Domain;
using MediatR;
using Tournaments.Application.Common.Interfaces;
using Tournaments.Domain.Enums;
using Tournaments.Domain.Repositories;

namespace Tournaments.Application.Features.Matches.UpdateGameWalkover;

public class UpdateGameWalkoverHandler : IRequestHandler<UpdateGameWalkoverCommand>
{
    private readonly IMatchSeriesRepository _matchRepository;
    private readonly ITournamentRepository? _tournamentRepository;
    private readonly IBracketProgressionService? _progressionService;
    private readonly ISystemSecuritySettingsRepository _securitySettingsRepository;
    private readonly IUnitOfWork? _unitOfWork;

    public UpdateGameWalkoverHandler(
        IMatchSeriesRepository matchRepository,
        ITournamentRepository? tournamentRepository = null,
        IBracketProgressionService? progressionService = null,
        ISystemSecuritySettingsRepository? securitySettingsRepository = null,
        IUnitOfWork? unitOfWork = null)
    {
        _matchRepository = matchRepository;
        _tournamentRepository = tournamentRepository;
        _progressionService = progressionService;
        _securitySettingsRepository = securitySettingsRepository ?? new DefaultSystemSecuritySettingsRepository();
        _unitOfWork = unitOfWork;
    }

    public UpdateGameWalkoverHandler(
        IMatchSeriesRepository matchRepository,
        IBracketProgressionService progressionService)
        : this(matchRepository, null, progressionService, null, null)
    {
    }

    public async Task Handle(UpdateGameWalkoverCommand request, CancellationToken cancellationToken)
    {
        var securitySettings = await _securitySettingsRepository.GetAsync(cancellationToken);
        securitySettings.EnsureResultSubmissionAllowed();

        var series = await _matchRepository.GetByIdAsync(request.MatchSeriesId, cancellationToken)
            ?? throw new DomainException($"Série '{request.MatchSeriesId}' não encontrada.");

        var tournament = _tournamentRepository != null ? await _tournamentRepository.GetByIdAsync(series.TournamentId, cancellationToken) : null;
        MatchResultGuard.EnsureSeriesAndTournamentReadyForResult(series, tournament);

        var existingGame = MatchResultGuard.ResolveExistingOrValidateNewGame(series, request.GameNumber);

        var wasCompleted = series.Status == MatchSeriesStatus.Completed;

        if (existingGame != null)
        {
            series.EnsureCanUpdateGameWinner(request.GameNumber, request.WinnerTeamId);
        }

        await MatchResultGuard.ExecuteAtomicAsync(_unitOfWork, async ct =>
        {
            // Se a série estava concluída e estamos editando um jogo existente, desfaz a progressão anterior com verificação de segurança downstream
            if (existingGame != null && wasCompleted && _progressionService != null)
            {
                await _progressionService.UndoProgressionOnlyAsync(series, ct);
            }

            series.UpdateGameWalkover(request.GameNumber, request.WinnerTeamId);
            await _matchRepository.UpdateAsync(series, ct);

            // Atualiza a progressão do torneio ou registra evento de mapa em andamento
            if (_progressionService != null)
            {
                await _progressionService.ProgressBracketAsync(series, ct);
            }
        }, cancellationToken);
    }
}
