using BuildingBlocks.Domain;
using MediatR;
using Tournaments.Contracts.Tournaments;
using Tournaments.Domain.Repositories;

namespace Tournaments.Application.Features.Tournaments.CloseRegistrations;

public class CloseRegistrationsHandler : IRequestHandler<CloseRegistrationsCommand, TournamentStatusUpdatedDto>
{
    private readonly ITournamentRepository _tournamentRepository;
    private readonly IDraftSessionRepository? _draftSessionRepository;
    private readonly ISystemSecuritySettingsRepository _securitySettingsRepository;

    public CloseRegistrationsHandler(
        ITournamentRepository tournamentRepository,
        IDraftSessionRepository? draftSessionRepository = null,
        ISystemSecuritySettingsRepository? securitySettingsRepository = null)
    {
        _tournamentRepository = tournamentRepository;
        _draftSessionRepository = draftSessionRepository;
        _securitySettingsRepository = securitySettingsRepository ?? new DefaultSystemSecuritySettingsRepository();
    }

    public async Task<TournamentStatusUpdatedDto> Handle(CloseRegistrationsCommand request, CancellationToken cancellationToken)
    {
        var securitySettings = await _securitySettingsRepository.GetAsync(cancellationToken);
        securitySettings.EnsureDraftPicksAllowed();

        var tournament = await _tournamentRepository.GetByIdAsync(request.TournamentId, cancellationToken)
            ?? throw new DomainException($"Torneio '{request.TournamentId}' não encontrado.");

        if (_draftSessionRepository is not null)
        {
            var draftSession = tournament.DraftSessionId.HasValue
                ? await _draftSessionRepository.GetByIdAsync(tournament.DraftSessionId.Value, cancellationToken)
                : await _draftSessionRepository.GetByTournamentIdAsync(tournament.Id, cancellationToken);

            if (draftSession is not null)
            {
                int totalRegistered = draftSession.TotalParticipantsCount;
                int minimumRequired = tournament.FormatConfig.TeamCount * 5;

                if (totalRegistered < minimumRequired)
                {
                    throw new DomainException(
                        $"Não é possível encerrar as inscrições e abrir o Draft com menos de {minimumRequired} jogadores ({tournament.FormatConfig.TeamCount} equipes x 5 titulares). Inscritos atuais: {totalRegistered}.");
                }
            }
        }

        tournament.CloseRegistrations();
        await _tournamentRepository.UpdateAsync(tournament, cancellationToken);

        return tournament.ToStatusUpdatedDto();
    }
}
