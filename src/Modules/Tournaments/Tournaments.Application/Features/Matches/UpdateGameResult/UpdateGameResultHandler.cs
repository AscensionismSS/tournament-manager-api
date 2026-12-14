using BuildingBlocks.Domain;
using MediatR;
using Tournaments.Application.Common.Interfaces;
using Tournaments.Domain.Entities;
using Tournaments.Domain.Enums;
using Tournaments.Domain.Repositories;

namespace Tournaments.Application.Features.Matches.UpdateGameResult;

public class UpdateGameResultHandler : IRequestHandler<UpdateGameResultCommand>, IRequestHandler<UpdateGameCommand>
{
    private readonly IMatchSeriesRepository _matchRepository;
    private readonly ITournamentRepository? _tournamentRepository;
    private readonly IBracketProgressionService? _progressionService;
    private readonly ISystemSecuritySettingsRepository _securitySettingsRepository;
    private readonly IUnitOfWork? _unitOfWork;

    public UpdateGameResultHandler(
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

    public UpdateGameResultHandler(
        IMatchSeriesRepository matchRepository,
        IBracketProgressionService progressionService)
        : this(matchRepository, null, progressionService, null, null)
    {
    }

    public async Task Handle(UpdateGameResultCommand request, CancellationToken cancellationToken)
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

        if (request.GameNumber <= 0)
        {
            throw new DomainException("O número do jogo deve ser maior que zero.");
        }

        var existingGame = series.Games.FirstOrDefault(g => g.GameNumber == request.GameNumber);
        if (existingGame == null)
        {
            if (request.GameNumber > series.Games.Count + 1)
            {
                throw new DomainException($"Não é possível registrar o Jogo #{request.GameNumber} antes de registrar o Jogo #{request.GameNumber - 1}.");
            }
            throw new DomainException($"Jogo número {request.GameNumber} não encontrado na série.");
        }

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

        series.EnsureCanUpdateGameWinner(request.GameNumber, request.WinnerTeamId);
        MatchGame.ValidateManualMetrics(request.DurationSeconds, request.TeamAKills, request.TeamBKills);

        await MatchResultGuard.ExecuteAtomicAsync(_unitOfWork, async ct =>
        {
            // Se a série estava concluída e estamos editando um jogo existente, desfaz a progressão anterior
            if (wasCompleted && _progressionService != null)
            {
                await _progressionService.UndoProgressionOnlyAsync(series, ct);
            }

            series.UpdateGame(
                request.GameNumber,
                request.WinnerTeamId,
                request.DurationSeconds,
                request.TeamAKills,
                request.TeamBKills,
                request.FirstPickTeamId,
                request.TeamABanHeroIds,
                request.TeamBBanHeroIds,
                request.DotaMatchId);

            await _matchRepository.UpdateAsync(series, ct);

            // Se a série foi concluída, avança o vencedor/perdedor para o próximo slot do mata-mata
            if (_progressionService != null)
            {
                await _progressionService.ProgressBracketAsync(series, ct);
            }
        }, cancellationToken);
    }

    public async Task Handle(UpdateGameCommand request, CancellationToken cancellationToken)
    {
        await Handle((UpdateGameResultCommand)request, cancellationToken);
    }
}
