using BuildingBlocks.Domain;
using MediatR;
using Tournaments.Application.Common.Interfaces;
using Tournaments.Domain.Enums;
using Tournaments.Domain.Repositories;

namespace Tournaments.Application.Features.Tournaments.DeleteTournament;

public class DeleteTournamentHandler : IRequestHandler<DeleteTournamentCommand>
{
    private readonly ITournamentRepository _tournamentRepository;
    private readonly IMatchSeriesRepository _matchRepository;
    private readonly IDraftSessionRepository _draftRepository;
    private readonly ISystemSecuritySettingsRepository _securitySettingsRepository;
    private readonly IUnitOfWork? _unitOfWork;

    public DeleteTournamentHandler(
        ITournamentRepository tournamentRepository,
        IMatchSeriesRepository matchRepository,
        IDraftSessionRepository draftRepository,
        ISystemSecuritySettingsRepository? securitySettingsRepository = null,
        IUnitOfWork? unitOfWork = null)
    {
        _tournamentRepository = tournamentRepository;
        _matchRepository = matchRepository;
        _draftRepository = draftRepository;
        _securitySettingsRepository = securitySettingsRepository ?? new DefaultSystemSecuritySettingsRepository();
        _unitOfWork = unitOfWork;
    }

    public async Task Handle(DeleteTournamentCommand request, CancellationToken cancellationToken)
    {
        var securitySettings = await _securitySettingsRepository.GetAsync(cancellationToken);
        securitySettings.EnsureTournamentCreationAllowed();

        var tournament = await _tournamentRepository.GetByIdAsync(request.TournamentId, cancellationToken)
            ?? throw new DomainException($"Torneio '{request.TournamentId}' não encontrado.");

        if (tournament.Status == TournamentStatus.Completed)
        {
            throw new DomainException("Torneios concluídos não podem ser excluídos pela plataforma.");
        }

        if (tournament.IsResultSubmissionLocked)
        {
            throw new DomainException("Este torneio está com os resultados travados pela administração e não pode ser excluído.");
        }

        // 1. Verifica e remove as partidas vinculadas (apenas se nenhuma tiver sido iniciada/jogada)
        var matches = await _matchRepository.GetByTournamentIdAsync(tournament.Id, cancellationToken);
        bool hasStartedOrPlayedMatches = matches.Any(m =>
            m.Games.Count > 0 ||
            m.ScoreTeamA > 0 ||
            m.ScoreTeamB > 0 ||
            m.Status == MatchSeriesStatus.InProgress ||
            m.Status == MatchSeriesStatus.Completed);

        if (hasStartedOrPlayedMatches)
        {
            throw new DomainException(
                "Não é possível excluir um torneio que já possui partidas iniciadas ou com resultados registrados. Reverta os resultados das partidas antes de excluir.");
        }

        var draftSession = await _draftRepository.GetByTournamentIdAsync(tournament.Id, cancellationToken);

        async Task DeleteAllAsync(CancellationToken ct)
        {
            if (matches.Count > 0)
            {
                await _matchRepository.RemoveRangeAsync(matches, ct);
            }

            if (draftSession != null)
            {
                await _draftRepository.DeleteAsync(draftSession, ct);
            }

            await _tournamentRepository.DeleteAsync(tournament, ct);
        }

        if (_unitOfWork != null)
        {
            await _unitOfWork.ExecuteInTransactionAsync(DeleteAllAsync, cancellationToken);
        }
        else
        {
            await DeleteAllAsync(cancellationToken);
        }
    }
}

