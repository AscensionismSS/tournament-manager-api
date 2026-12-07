namespace Identity.Contracts.TsurusLive;

/// <summary>
/// Card de streamer da comunidade Tsurus com identidade, Steam/Dota IDs, link da Twitch e status ao vivo.
/// </summary>
public record TsurusStreamerDto(
    Guid UserId,
    string DisplayName,
    string? PersonaName,
    string? AvatarUrl,
    string? SteamId,
    string? SteamProfileUrl,
    string? DotaFriendId,
    string TwitchLogin,
    string TwitchChannelUrl,
    bool IsLive,
    string? StreamTitle = null,
    string? GameName = null,
    int? ViewerCount = null,
    DateTime? StartedAtUtc = null,
    DateTime? LastLiveAtUtc = null
);

/// <summary>
/// Payload completo da aba Tsurus Live (Live Now e Streamers).
/// </summary>
public record TsurusLiveOverviewDto(
    bool IsLiveStatusConfigured,
    DateTime SyncedAtUtc,
    int LiveCount,
    int TotalStreamers,
    IReadOnlyList<TsurusStreamerDto> LiveNow,
    IReadOnlyList<TsurusStreamerDto> Streamers
);
