using Tournaments.Contracts.Draft;

namespace Tournaments.Contracts.Tournaments;

public record TournamentTeamDto(
    Guid Id,
    string Name,
    Guid? CaptainId = null,
    IReadOnlyList<DraftPlayerDto>? Starters = null,
    IReadOnlyList<DraftPlayerDto>? Reserves = null
);
