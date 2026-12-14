using Identity.Contracts.Preferences;

namespace Identity.Contracts.Auth;

/// <summary>
/// Contrato de sessão autenticada retornado pelo login e pelo registro por convite.
/// Compõe o token JWT com o perfil do usuário autenticado sem duplicar campos.
/// </summary>
public record AuthSessionDto(
    string Token,
    DateTime ExpiresAtUtc,
    CurrentUserProfileDto User,
    string? RefreshToken = null,
    DateTime? RefreshTokenExpiresAtUtc = null
);

/// <summary>
/// Contrato de resposta ao encerrar sessão (POST /api/v1/auth/logout e POST /api/v1/auth/logout-all).
/// </summary>
public record LogoutResponseDto(
    string Message,
    bool RevokedAllSessions
);

/// <summary>
/// Contrato completo do perfil privado do usuário autenticado (GET /api/v1/auth/me e composição em AuthSessionDto).
/// </summary>
public record CurrentUserProfileDto(
    Guid UserId,
    string Email,
    string DisplayName,
    string Role,
    string? SteamId,
    bool IsSteamLocked,
    int? DotaRankTier,
    int? DotaLeaderboardRank,
    string? DotaPersonaName,
    string? DotaAvatarUrl,
    IReadOnlyList<string> Roles,
    string? PreferredRole = null,
    GeneralPreferencesDto? GeneralPreferences = null,
    bool IsRootOwner = false,
    string? TwitchLogin = null,
    string? TwitchChannelUrl = null,
    bool ShowInTsurusLive = true
)
{
    public bool IsSteamLinked => !string.IsNullOrWhiteSpace(SteamId) && SteamId != "0";
    public bool IsTwitchLinked => !string.IsNullOrWhiteSpace(TwitchLogin);
}

/// <summary>
/// Contrato específico de status de vinculação Steam (POST /api/v1/auth/link-steam e POST /api/v1/auth/users/{userId}/unlock-steam).
/// </summary>
public record SteamLinkStatusDto(
    Guid UserId,
    string? SteamId,
    bool IsSteamLocked,
    int? DotaRankTier,
    int? DotaLeaderboardRank,
    string? DotaPersonaName,
    string? DotaAvatarUrl
)
{
    public bool IsSteamLinked => !string.IsNullOrWhiteSpace(SteamId) && SteamId != "0";
}

/// <summary>
/// Evento em tempo real (SignalR ReceiveSteamUnlocked) enviado ao usuário quando sua conta Steam é desbloqueada.
/// </summary>
public record SteamUnlockedEventDto(
    Guid UserId,
    bool IsSteamLinked,
    bool IsSteamLocked,
    DateTime UnlockedAtUtc
);

/// <summary>
/// Contrato enxuto retornado ao atualizar as funções competitivas do usuário (PUT /api/v1/auth/roles).
/// </summary>
public record UserRolesDto(
    Guid UserId,
    IReadOnlyList<string> Roles,
    string? PreferredRole
);

/// <summary>
/// Contrato específico de status de vinculação da Twitch (PUT/DELETE /api/v1/auth/twitch).
/// </summary>
public record TwitchLinkStatusDto(
    Guid UserId,
    string? TwitchLogin,
    string? TwitchChannelUrl,
    bool ShowInTsurusLive = true
)
{
    public bool IsTwitchLinked => !string.IsNullOrWhiteSpace(TwitchLogin);
}
