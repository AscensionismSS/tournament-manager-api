using MediatR;
using Tournaments.Application.Features.Draft;
using Tournaments.Contracts.Tournaments;
using Tournaments.Domain.Enums;
using Tournaments.Domain.Repositories;

namespace Tournaments.Application.Features.Tournaments.GetTournamentById;

public class GetTournamentByIdHandler : IRequestHandler<GetTournamentByIdQuery, TournamentDto?>
{
    private readonly ITournamentRepository _tournamentRepository;
    private readonly IDraftSessionRepository? _draftRepository;

    public GetTournamentByIdHandler(
        ITournamentRepository tournamentRepository,
        IDraftSessionRepository? draftRepository = null)
    {
        _tournamentRepository = tournamentRepository;
        _draftRepository = draftRepository;
    }

    public async Task<TournamentDto?> Handle(GetTournamentByIdQuery request, CancellationToken cancellationToken)
    {
        var tournament = await _tournamentRepository.GetByIdAsync(request.Id, cancellationToken);
        if (tournament == null) return null;

        int? playerCount = null;
        IReadOnlyList<TournamentRegisteredPlayerDto>? playerPool = null;
        Domain.Entities.DraftSession? session = null;

        if (_draftRepository != null)
        {
            session = tournament.DraftSessionId.HasValue
                ? await _draftRepository.GetByIdAsync(tournament.DraftSessionId.Value, cancellationToken)
                : await _draftRepository.GetByTournamentIdAsync(tournament.Id, cancellationToken);

            if (session != null)
            {
                playerCount = session.TotalParticipantsCount;
                if (tournament.Status is TournamentStatus.RegistrationOpen or TournamentStatus.Drafting)
                {
                    playerPool = session.PlayerPool.Select(p => p.ToRegisteredPlayerDto()).ToList();
                }
            }
        }

        return tournament.ToDto(playerCount, playerPool, session);
    }
}
