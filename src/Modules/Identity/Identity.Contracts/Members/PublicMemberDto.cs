namespace Identity.Contracts.Members;

/// <summary>
/// Contrato público (Context-Specific DTO) para listagem no diretório de jogadores e seleção no draft.
/// Expõe exclusivamente dados competitivos públicos — sem e-mail, cargo administrativo, status de conta ou flags internas.
/// </summary>
public record PublicMemberDto(
    Guid UserId,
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
