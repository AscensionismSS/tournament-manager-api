namespace Identity.Application.Common.Interfaces;

public record TwitchLiveStreamInfo(
    string UserLogin,
    string? Title,
    string? GameName,
    int? ViewerCount,
    DateTime? StartedAtUtc
);

public record TwitchLiveStatusResult(
    bool IsConfigured,
    IReadOnlySet<string> LiveLogins,
    DateTime SyncedAtUtc,
    IReadOnlyDictionary<string, TwitchLiveStreamInfo>? LiveStreams = null
);

public interface ITwitchLiveStatusService
{
    Task<TwitchLiveStatusResult> GetLiveLoginsAsync(IEnumerable<string> twitchLogins, CancellationToken ct = default);
}
