namespace Tournaments.Contracts.Players;

/// <summary>
/// Perfil público competitivo do jogador (sem dados sensíveis como E-mail ou StatusReason).
/// </summary>
public record PlayerProfileSummaryDto(
    string DisplayName,
    string? PersonaName,
    string? AvatarUrl,
    string? SteamId,
    string? SteamProfileUrl,
    string? DotaFriendId,
    int? RankTier,
    int? LeaderboardRank,
    IReadOnlyList<string> Roles,
    string? PreferredRole,
    string? TwitchLogin = null,
    string? TwitchChannelUrl = null
);

public record PlayerStatsDto(
    PlayerProfileSummaryDto Profile,
    Guid? FilteredTournamentId,
    PlayerOverviewSummaryDto Summary,
    IReadOnlyList<PlayerHeroPoolItemDto> HeroPool,
    PlayerPersonalRecordsDto PersonalRecords,
    IReadOnlyList<PlayerTournamentOptionDto> AvailableTournaments
);

public record PlayerOverviewSummaryDto(
    int TotalGames,
    int Wins,
    int Losses,
    double WinRate,
    double AvgKda,
    int TournamentsPlayed,
    int TitlesWon
);

public record PlayerHeroPoolItemDto(
    int HeroId,
    string? HeroName,
    int Games,
    int Wins,
    int Losses,
    double WinRate,
    double AvgKills,
    double AvgDeaths,
    double AvgAssists,
    double AvgKda,
    double AvgGpm,
    double AvgXpm,
    double AvgHeroDamage
);

public record PlayerPersonalRecordsDto(
    PlayerRecordEntryDto? MostKills,
    PlayerRecordEntryDto? MostAssists,
    PlayerRecordEntryDto? HighestGpm,
    PlayerRecordEntryDto? HighestXpm,
    PlayerRecordEntryDto? HighestHeroDamage,
    PlayerRecordEntryDto? HighestTowerDamage,
    PlayerRecordEntryDto? HighestHeroHealing,
    PlayerRecordEntryDto? MostWardsPlaced
);

public record PlayerRecordEntryDto(
    long Value,
    int HeroId,
    string? HeroName,
    Guid TournamentId,
    string TournamentName,
    Guid MatchSeriesId,
    int GameNumber,
    long DurationSeconds,
    int? Kills = null,
    int? Deaths = null,
    int? Assists = null
);

public record PlayerTournamentOptionDto(
    Guid TournamentId,
    string TournamentName
);

public record PlayerTitlesDto(
    int TotalTitles,
    int RunnerUpCount,
    int Top3Count,
    IReadOnlyList<PlayerTitleEntryDto> Titles,
    IReadOnlyList<PlayerTournamentHistoryItemDto> TournamentsHistory,
    IReadOnlyList<PlayerEditionAwardDto>? EditionAwards = null
);

public record PlayerEditionAwardDto(
    Guid TournamentId,
    string TournamentName,
    string? BannerUrl,
    Guid TeamId,
    string TeamName,
    string AwardCode,
    string Category,
    string Title,
    string Description,
    double Value,
    string DisplayValue,
    int HeroId,
    string? HeroName,
    Guid MatchSeriesId,
    int GameNumber,
    DateTime AwardedAtUtc
);

public record PlayerTitleEntryDto(
    Guid TournamentId,
    string TournamentName,
    string? BannerUrl,
    Guid TeamId,
    string TeamName,
    string RoleInTeam,
    DateTime AwardedAtUtc
);

public record PlayerTournamentHistoryItemDto(
    Guid TournamentId,
    string TournamentName,
    string? BannerUrl,
    string Status,
    Guid TeamId,
    string TeamName,
    string RoleInTeam,
    string Placement,
    int GamesPlayed,
    int Wins,
    int Losses,
    double AvgKda,
    DateTime CreatedAtUtc
);

public record PlayerMatchesPageDto(
    int Page,
    int PageSize,
    int TotalCount,
    int TotalPages,
    IReadOnlyList<PlayerMatchHistoryItemDto> Items
);

public record PlayerMatchHistoryItemDto(
    Guid MatchSeriesId,
    Guid TournamentId,
    string TournamentName,
    int GameNumber,
    long? DotaMatchId,
    Guid TeamId,
    string TeamName,
    bool IsWin,
    string ResultSource,
    bool IsWalkover,
    long DurationSeconds,
    int? HeroId,
    string? HeroName,
    int? Kills,
    int? Deaths,
    int? Assists,
    string? TournamentBannerUrl = null
);
