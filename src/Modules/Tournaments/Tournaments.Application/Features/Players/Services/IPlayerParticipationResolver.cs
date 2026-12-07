using Tournaments.Domain.Entities;

namespace Tournaments.Application.Features.Players.Services;

public sealed record PlayerTournamentParticipation(
    Tournament Tournament,
    Guid TeamId,
    string TeamName,
    string RoleInTeam,
    string Placement,
    IReadOnlySet<Guid> MatchedPlayerIds
);

public sealed record PlayerGameEntry(
    Tournament Tournament,
    MatchSeries Series,
    MatchGame Game,
    Guid TeamId,
    string TeamName,
    Guid? OpponentTeamId,
    string? OpponentTeamName,
    bool IsTeamA,
    bool IsWin,
    PlayerGameStats? Stats
);

public interface IPlayerParticipationResolver
{
    IReadOnlyList<PlayerTournamentParticipation> ResolveParticipations(
        Guid playerId,
        string? steamId,
        IReadOnlyList<Tournament> tournaments,
        IReadOnlyList<DraftSession> draftSessions,
        IReadOnlyList<MatchSeries> allSeries);

    IReadOnlyList<PlayerGameEntry> ResolvePlayerGames(
        IReadOnlyList<PlayerTournamentParticipation> participations,
        IReadOnlyList<MatchSeries> allSeries,
        Guid? filterTournamentId = null);
}
