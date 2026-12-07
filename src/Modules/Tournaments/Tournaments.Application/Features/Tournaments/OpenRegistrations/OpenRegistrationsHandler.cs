using BuildingBlocks.Domain;
using MediatR;
using Tournaments.Application.Features.Draft;
using Tournaments.Contracts.Tournaments;
using Tournaments.Domain.Entities;
using Tournaments.Domain.Enums;
using Tournaments.Domain.Repositories;

namespace Tournaments.Application.Features.Tournaments.OpenRegistrations;

public class OpenRegistrationsHandler : IRequestHandler<OpenRegistrationsCommand, TournamentStatusUpdatedDto>
{
    private readonly ITournamentRepository _tournamentRepository;
    private readonly IDraftSessionRepository? _draftSessionRepository;
    private readonly ISystemSecuritySettingsRepository _securitySettingsRepository;

    public OpenRegistrationsHandler(
        ITournamentRepository tournamentRepository,
        IDraftSessionRepository? draftSessionRepository = null,
        ISystemSecuritySettingsRepository? securitySettingsRepository = null)
    {
        _tournamentRepository = tournamentRepository;
        _draftSessionRepository = draftSessionRepository;
        _securitySettingsRepository = securitySettingsRepository ?? new DefaultSystemSecuritySettingsRepository();
    }

    public async Task<TournamentStatusUpdatedDto> Handle(OpenRegistrationsCommand request, CancellationToken cancellationToken)
    {
        var securitySettings = await _securitySettingsRepository.GetAsync(cancellationToken);
        securitySettings.EnsureTournamentRegistrationAllowed();

        var tournament = await _tournamentRepository.GetByIdAsync(request.TournamentId, cancellationToken)
            ?? throw new DomainException($"Torneio '{request.TournamentId}' não encontrado.");

        if (_draftSessionRepository != null)
        {
            var draftSession = tournament.DraftSessionId.HasValue
                ? await _draftSessionRepository.GetByIdAsync(tournament.DraftSessionId.Value, cancellationToken)
                : await _draftSessionRepository.GetByTournamentIdAsync(tournament.Id, cancellationToken);

            if (draftSession != null && draftSession.State != DraftState.SelectingCaptains)
            {
                throw new DomainException("Não é possível reabrir as inscrições após o avanço do Draft além da seleção de capitães.");
            }
        }

        tournament.OpenRegistrations();
        await _tournamentRepository.UpdateAsync(tournament, cancellationToken);

        return tournament.ToStatusUpdatedDto();
    }
}
