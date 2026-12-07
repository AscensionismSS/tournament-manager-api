using BuildingBlocks.Domain;
using MediatR;
using Tournaments.Application.Common.Interfaces;
using Tournaments.Contracts.Draft;
using Tournaments.Domain.Enums;
using Tournaments.Domain.Repositories;

namespace Tournaments.Application.Features.Draft.RemovePlayerFromPool;

public class RemovePlayerFromPoolHandler : IRequestHandler<RemovePlayerFromPoolCommand, DraftStateSnapshotDto>
{
    private readonly IDraftSessionRepository _draftRepository;
    private readonly ITournamentRepository _tournamentRepository;
    private readonly ITournamentRealtimeNotifier _notifier;
    private readonly ISystemSecuritySettingsRepository _securitySettingsRepository;

    public RemovePlayerFromPoolHandler(
        IDraftSessionRepository draftRepository,
        ITournamentRepository tournamentRepository,
        ITournamentRealtimeNotifier notifier,
        ISystemSecuritySettingsRepository? securitySettingsRepository = null)
    {
        _draftRepository = draftRepository;
        _tournamentRepository = tournamentRepository;
        _notifier = notifier;
        _securitySettingsRepository = securitySettingsRepository ?? new DefaultSystemSecuritySettingsRepository();
    }

    public async Task<DraftStateSnapshotDto> Handle(RemovePlayerFromPoolCommand request, CancellationToken cancellationToken)
    {
        var securitySettings = await _securitySettingsRepository.GetAsync(cancellationToken);

        var session = await _draftRepository.GetByIdAsync(request.DraftSessionId, cancellationToken)
            ?? throw new DomainException($"Sessão de Draft '{request.DraftSessionId}' não encontrada.");

        var tournament = await _tournamentRepository.GetByIdAsync(session.TournamentId, cancellationToken);
        if (tournament != null)
        {
            if (tournament.Status == TournamentStatus.Drafting)
            {
                if (!request.IsAdmin)
                {
                    throw new DomainException("As inscrições foram encerradas e o Draft já iniciou. Solicite a um administrador caso precise sair.");
                }

                securitySettings.EnsureDraftPicksAllowed();

                int totalRegistered = session.TotalParticipantsCount;
                int minimumRequired = tournament.FormatConfig.TeamCount * 5;

                if (totalRegistered - 1 < minimumRequired)
                {
                    throw new DomainException(
                        $"Não é possível remover este jogador durante o Draft pois o torneio ficaria abaixo do mínimo de {minimumRequired} jogadores ({tournament.FormatConfig.TeamCount} equipes x 5 titulares). Reabra as inscrições ou adicione um novo jogador antes de remover.");
                }
            }
            else if (tournament.Status == TournamentStatus.RegistrationOpen || tournament.Status == TournamentStatus.Draft)
            {
                securitySettings.EnsureTournamentRegistrationAllowed();
            }
            else
            {
                throw new DomainException("As inscrições do torneio estão encerradas ou o torneio já iniciou. Não é permitido cancelar a inscrição.");
            }
        }
        else
        {
            securitySettings.EnsureTournamentRegistrationAllowed();
        }

        session.RemovePlayerFromPool(request.PlayerId, request.ActingUserId, request.IsAdmin, request.ExpectedVersion);
        await _draftRepository.UpdateAsync(session, cancellationToken);

        var snapshot = DraftSnapshotMapper.ToSnapshotDto(session);
        await _notifier.NotifyDraftStateSnapshotAsync(session.TournamentId, snapshot, cancellationToken);

        return snapshot;
    }
}
