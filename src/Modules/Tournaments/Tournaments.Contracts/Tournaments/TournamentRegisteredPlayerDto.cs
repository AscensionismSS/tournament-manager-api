namespace Tournaments.Contracts.Tournaments;

/// <summary>
/// Contrato específico (Context-Specific DTO) para jogadores inscritos no pool de um torneio (TournamentDto).
/// </summary>
public record TournamentRegisteredPlayerDto(
    Guid Id,
    string Name,
    string? ExternalUserId,
    IReadOnlyList<string>? Roles = null,
    string? PreferredRole = null,
    int? RankTier = null,
    string? AvatarUrl = null,
    string? DotaFriendId = null,
    string? SteamProfileUrl = null
);
