namespace Tournaments.Contracts.Tournaments;

public record TournamentAwardsDto(
    Guid TournamentId,
    string TournamentName,
    string? BannerUrl,
    string Status,
    DateTime? CompletedAtUtc,
    IReadOnlyList<TournamentPodiumEntryDto> Podium,
    IReadOnlyList<TournamentEditionAwardDto> EditionRecords
);

public record TournamentPodiumEntryDto(
    string Placement,
    int Rank,
    Guid TeamId,
    string TeamName,
    IReadOnlyList<TournamentPodiumPlayerDto> Players
);

public record TournamentPodiumPlayerDto(
    Guid PlayerId,
    string Name,
    string RoleInTeam,
    string? AvatarUrl
);

public record TournamentEditionAwardDto(
    string AwardCode,
    string Category,
    string Title,
    string Description,
    Guid TeamId,
    string TeamName,
    Guid PlayerId,
    string PlayerName,
    double Value,
    string DisplayValue,
    int HeroId,
    string? HeroName,
    Guid MatchSeriesId,
    int GameNumber,
    DateTime AwardedAtUtc
);
