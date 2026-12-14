using BuildingBlocks.Domain;
using MediatR;
using Tournaments.Application.Common.Interfaces;
using Tournaments.Contracts.Draft;
using Tournaments.Domain.Enums;
using Tournaments.Domain.Repositories;

namespace Tournaments.Application.Features.Draft.ConfirmSubstitution;

public class ConfirmSubstitutionHandler : IRequestHandler<ConfirmSubstitutionCommand, DraftStateSnapshotDto>
{
    private readonly IDraftSessionRepository _draftRepository;
    private readonly ITournamentRealtimeNotifier _notifier;
    private readonly ISystemSecuritySettingsRepository _securitySettingsRepository;
    private readonly ITournamentRepository? _tournamentRepository;

    public ConfirmSubstitutionHandler(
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

    public async Task<DraftStateSnapshotDto> Handle(ConfirmSubstitutionCommand request, CancellationToken cancellationToken)
    {
        var securitySettings = await _securitySettingsRepository.GetAsync(cancellationToken);
        securitySettings.EnsureDraftPicksAllowed();

        var session = await _draftRepository.GetByIdAsync(request.DraftSessionId, cancellationToken)
            ?? throw new DomainException($"Sessão de Draft '{request.DraftSessionId}' não encontrada.");

        if (_tournamentRepository is not null)
        {
            var tournament = await _tournamentRepository.GetByIdAsync(session.TournamentId, cancellationToken);
            if (tournament is not null && (tournament.Status == TournamentStatus.Completed || tournament.Status == TournamentStatus.Canceled))
            {
                throw new DomainException("Não é possível confirmar substituições em um torneio já concluído ou cancelado.");
            }
        }

        session.ConfirmSubstitution(request.NewPlayerId, request.ExpectedVersion);
        await _draftRepository.UpdateAsync(session, cancellationToken);

        var snapshot = DraftSnapshotMapper.ToSnapshotDto(session);
        await _notifier.NotifyDraftStateSnapshotAsync(session.TournamentId, snapshot, cancellationToken);

        return snapshot;
    }
}
