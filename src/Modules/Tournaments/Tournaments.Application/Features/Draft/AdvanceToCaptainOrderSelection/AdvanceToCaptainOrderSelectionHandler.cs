using BuildingBlocks.Domain;
using MediatR;
using Tournaments.Application.Common.Interfaces;
using Tournaments.Contracts.Draft;
using Tournaments.Domain.Enums;
using Tournaments.Domain.Repositories;

namespace Tournaments.Application.Features.Draft.AdvanceToCaptainOrderSelection;

public class AdvanceToCaptainOrderSelectionHandler : IRequestHandler<AdvanceToCaptainOrderSelectionCommand, DraftStateSnapshotDto>
{
    private readonly IDraftSessionRepository _draftRepository;
    private readonly ITournamentRealtimeNotifier _notifier;
    private readonly ISystemSecuritySettingsRepository _securitySettingsRepository;
    private readonly ITournamentRepository? _tournamentRepository;

    public AdvanceToCaptainOrderSelectionHandler(
        IDraftSessionRepository draftRepository,
        ITournamentRealtimeNotifier notifier,
        ISystemSecuritySettingsRepository? securitySettingsRepository = null,
        ITournamentRepository? tournamentRepository = null)
    {
        _draftRepository = draftRepository;
        _notifier = notifier;
        _securitySettingsRepository = securitySettingsRepository ?? new DefaultSystemSecuritySettingsRepository();
        _tournamentRepository = tournamentRepository;
    }

    public async Task<DraftStateSnapshotDto> Handle(AdvanceToCaptainOrderSelectionCommand request, CancellationToken cancellationToken)
    {
        var securitySettings = await _securitySettingsRepository.GetAsync(cancellationToken);
        securitySettings.EnsureDraftPicksAllowed();

        var session = await _draftRepository.GetByIdAsync(request.DraftSessionId, cancellationToken)
            ?? throw new DomainException($"Sessão de Draft '{request.DraftSessionId}' não encontrada.");

        if (_tournamentRepository is not null)
        {
            var tournament = await _tournamentRepository.GetByIdAsync(session.TournamentId, cancellationToken);
            if (tournament is not null && tournament.Status == TournamentStatus.RegistrationOpen)
            {
                throw new DomainException("Encerre as inscrições e clique em 'Iniciar Draft' antes de avançar para a ordem de turnos.");
            }
        }

        session.AdvanceToCaptainOrderSelection(request.ExpectedVersion);
        await _draftRepository.UpdateAsync(session, cancellationToken);

        var snapshot = DraftSnapshotMapper.ToSnapshotDto(session);
        await _notifier.NotifyDraftStateSnapshotAsync(session.TournamentId, snapshot, cancellationToken);

        return snapshot;
    }
}
