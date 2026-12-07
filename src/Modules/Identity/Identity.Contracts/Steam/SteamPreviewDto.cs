namespace Identity.Contracts.Steam;

/// <summary>
/// Contrato de pré-visualização de perfil Steam (GET /api/v1/auth/preview-steam).
/// Utiliza string para SteamId evitando perda de precisão de 64 bits (IEEE-754) em clientes Web/JS.
/// </summary>
public record SteamPreviewDto(
    string SteamId,
    string PersonaName,
    string? AvatarUrl,
    int? RankTier,
    int? LeaderboardRank,
    bool IsAlreadyInUse,
    string? AlreadyInUseMessage,
    string? ProfileUrl = null
);
