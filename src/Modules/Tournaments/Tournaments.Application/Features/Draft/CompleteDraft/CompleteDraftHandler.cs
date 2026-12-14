using BuildingBlocks.Domain;
using MediatR;
using Tournaments.Application.Common.Interfaces;
using Tournaments.Contracts.Draft;
using Tournaments.Domain.Repositories;

namespace Tournaments.Application.Features.Draft.CompleteDraft;

public class CompleteDraftHandler : IRequestHandler<CompleteDraftCommand, DraftStateSnapshotDto>
{
    private readonly IDraftSessionRepository _draftRepository;
    private readonly ITournamentRepository _tournamentRepository;
    private readonly ITournamentRealtimeNotifier _notifier;
    private readonly ISystemSecuritySettingsRepository _securitySettingsRepository;
    private readonly IUnitOfWork? _unitOfWork;

    public CompleteDraftHandler(
        IDraftSessionRepository draftRepository,
        ITournamentRepository tournamentRepository,
        ITournamentRealtimeNotifier notifier,
        ISystemSecuritySettingsRepository? securitySettingsRepository = null,
        IUnitOfWork? unitOfWork = null)
    {
        _draftRepository = draftRepository;
        _tournamentRepository = tournamentRepository;
        _notifier = notifier;
        _securitySettingsRepository = securitySettingsRepository ?? new DefaultSystemSecuritySettingsRepository();
        _unitOfWork = unitOfWork;
    }

    public async Task<DraftStateSnapshotDto> Handle(CompleteDraftCommand request, CancellationToken cancellationToken)
    {
        var securitySettings = await _securitySettingsRepository.GetAsync(cancellationToken);
        securitySettings.EnsureDraftPicksAllowed();

        var session = await _draftRepository.GetByIdAsync(request.DraftSessionId, cancellationToken)
            ?? throw new DomainException($"Sessão de Draft '{request.DraftSessionId}' não encontrada.");

        await DraftTournamentGuard.EnsureTournamentAllowsDraftMutationAsync(
            _tournamentRepository,
            session.TournamentId,
            "concluir o draft",
            cancellationToken);

        Domain.Entities.Tournament? tournament = null;
        await Matches.MatchResultGuard.ExecuteAtomicAsync(_unitOfWork, async ct =>
        {
            session.CompleteDraft(request.ExpectedVersion);
            await _draftRepository.UpdateAsync(session, ct);

            // Se houver torneio vinculado, exporta os times para o torneio
            tournament = await _tournamentRepository.GetByIdAsync(session.TournamentId, ct);
            if (tournament != null)
            {
                foreach (var team in session.Teams)
                {
                    if (!tournament.Teams.Any(t => t.Id == team.Id))
                    {
                        tournament.AddTeam(team.Id, team.Name);
                    }
                }
                await _tournamentRepository.UpdateAsync(tournament, ct);
            }
        }, cancellationToken);

        var snapshot = DraftSnapshotMapper.ToSnapshotDto(session);
        await _notifier.NotifyDraftCompletedAsync(
            session.TournamentId,
            new DraftCompletedEventDto(session.Id, session.TournamentId, session.DraftVersion, tournament?.Name),
            cancellationToken);

        return snapshot;
    }
}
