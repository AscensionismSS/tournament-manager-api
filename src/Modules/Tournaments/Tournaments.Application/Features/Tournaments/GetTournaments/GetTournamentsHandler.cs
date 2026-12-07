using MediatR;
using Tournaments.Contracts.Tournaments;
using Tournaments.Domain.Entities;
using Tournaments.Domain.Repositories;

namespace Tournaments.Application.Features.Tournaments.GetTournaments;

public class GetTournamentsHandler : IRequestHandler<GetTournamentsQuery, IReadOnlyList<TournamentSummaryDto>>
{
    private readonly ITournamentRepository _tournamentRepository;
    private readonly IDraftSessionRepository? _draftRepository;

    public GetTournamentsHandler(
        ITournamentRepository tournamentRepository,
        IDraftSessionRepository? draftRepository = null)
    {
        _tournamentRepository = tournamentRepository;
        _draftRepository = draftRepository;
    }

    public async Task<IReadOnlyList<TournamentSummaryDto>> Handle(GetTournamentsQuery request, CancellationToken cancellationToken)
    {
        var tournaments = await _tournamentRepository.GetAllAsync(cancellationToken);

        if (request.Status.HasValue)
        {
            tournaments = tournaments.Where(t => t.Status == request.Status.Value).ToList();
        }

        var ordered = tournaments.OrderByDescending(t => t.CreatedAtUtc).ToList();

        IReadOnlyDictionary<Guid, DraftSession>? sessionsById = null;
        if (_draftRepository != null)
        {
            var draftIds = ordered
                .Where(t => t.DraftSessionId.HasValue)
                .Select(t => t.DraftSessionId!.Value)
                .Distinct()
                .ToList();

            if (draftIds.Count > 0)
            {
                sessionsById = await _draftRepository.GetByIdsAsync(draftIds, cancellationToken);
            }
        }

        var result = new List<TournamentSummaryDto>(ordered.Count);
        foreach (var t in ordered)
        {
            int? playerCount = null;
            if (t.DraftSessionId.HasValue &&
                sessionsById != null &&
                sessionsById.TryGetValue(t.DraftSessionId.Value, out var session))
            {
                playerCount = session.TotalParticipantsCount;
            }

            result.Add(t.ToSummaryDto(playerCount));
        }

        return result;
    }
}
