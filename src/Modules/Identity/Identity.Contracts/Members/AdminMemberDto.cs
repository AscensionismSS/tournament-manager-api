namespace Identity.Contracts.Members;

/// <summary>
/// Contrato administrativo (Context-Specific DTO) exclusivo para gestão de membros no painel Admin.
/// Inclui metadados administrativos (e-mail mascarado, cargo, status de conta, elegibilidade e autoridade raiz).
/// </summary>
public record AdminMemberDto(
    Guid UserId,
    string Email,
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
    string Role,
    bool IsSteamLocked,
    bool IsActive = true,
    string? StatusReason = null,
    bool IsTournamentEligible = true,
    bool IsRootOwner = false
);
