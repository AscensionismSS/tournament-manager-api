using BuildingBlocks.Domain;
using MediatR;
using Tournaments.Application.Common.Interfaces;
using Tournaments.Domain.Enums;
using Tournaments.Domain.Repositories;

namespace Tournaments.Application.Features.Matches.RemoveLastGame;

public class RemoveLastGameHandler : IRequestHandler<RemoveLastGameCommand>
{
    private readonly IMatchSeriesRepository _matchRepository;
    private readonly IBracketProgressionService _progressionService;
    private readonly ITournamentRepository? _tournamentRepository;
    private readonly ISystemSecuritySettingsRepository _securitySettingsRepository;
    private readonly IUnitOfWork? _unitOfWork;

    public RemoveLastGameHandler(
        IMatchSeriesRepository matchRepository,
        IBracketProgressionService progressionService)
        : this(matchRepository, progressionService, null, null, null)
    {
    }

    public RemoveLastGameHandler(
        IMatchSeriesRepository matchRepository,
        IBracketProgressionService progressionService,
        ITournamentRepository? tournamentRepository,
        ISystemSecuritySettingsRepository? securitySettingsRepository = null,
        IUnitOfWork? unitOfWork = null)
    {
        _matchRepository = matchRepository;
        _progressionService = progressionService;
        _tournamentRepository = tournamentRepository;
        _securitySettingsRepository = securitySettingsRepository ?? new DefaultSystemSecuritySettingsRepository();
        _unitOfWork = unitOfWork;
    }

    public async Task Handle(RemoveLastGameCommand request, CancellationToken cancellationToken)
    {
        var securitySettings = await _securitySettingsRepository.GetAsync(cancellationToken);
        securitySettings.EnsureResultSubmissionAllowed();

        var series = await _matchRepository.GetByIdAsync(request.MatchSeriesId, cancellationToken)
            ?? throw new DomainException($"Série '{request.MatchSeriesId}' não encontrada.");

        var tournament = _tournamentRepository != null ? await _tournamentRepository.GetByIdAsync(series.TournamentId, cancellationToken) : null;
        MatchResultGuard.EnsureTournamentAllowsResultModification(tournament);

        await MatchResultGuard.ExecuteAtomicAsync(_unitOfWork, async ct =>
        {
            // Se a série estava concluída, desfaz a promoção de time na partida seguinte
            if (series.Status == MatchSeriesStatus.Completed)
            {
                await _progressionService.UndoProgressionOnlyAsync(series, ct);
            }

            series.RemoveLastGame();
            await _matchRepository.UpdateAsync(series, ct);
        }, cancellationToken);
    }
}
