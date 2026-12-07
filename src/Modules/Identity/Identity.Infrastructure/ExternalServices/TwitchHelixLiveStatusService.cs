using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;
using Identity.Application.Common.Interfaces;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Identity.Infrastructure.ExternalServices;

public class TwitchHelixLiveStatusService : ITwitchLiveStatusService
{
    private const string AppTokenCacheKey = "Twitch:AppAccessToken";
    private const string HelixStreamsUrl = "https://api.twitch.tv/helix/streams";
    private const string OAuthTokenUrl = "https://id.twitch.tv/oauth2/token";
    private const int MaxLoginsPerRequest = 100;

    private readonly HttpClient _httpClient;
    private readonly IMemoryCache _cache;
    private readonly IOptions<TwitchOptions> _options;
    private readonly ILogger<TwitchHelixLiveStatusService> _logger;
    private readonly SemaphoreSlim _tokenLock = new(1, 1);

    public TwitchHelixLiveStatusService(
        HttpClient httpClient,
        IMemoryCache cache,
        IOptions<TwitchOptions> options,
        ILogger<TwitchHelixLiveStatusService> logger)
    {
        _httpClient = httpClient;
        _cache = cache;
        _options = options;
        _logger = logger;
    }

    public async Task<TwitchLiveStatusResult> GetLiveLoginsAsync(IEnumerable<string> twitchLogins, CancellationToken ct = default)
    {
        var opts = _options.Value;
        if (string.IsNullOrWhiteSpace(opts.ClientId) || string.IsNullOrWhiteSpace(opts.ClientSecret))
        {
            return new TwitchLiveStatusResult(
                IsConfigured: false,
                LiveLogins: new HashSet<string>(StringComparer.OrdinalIgnoreCase),
                SyncedAtUtc: DateTime.UtcNow,
                LiveStreams: new Dictionary<string, TwitchLiveStreamInfo>(StringComparer.OrdinalIgnoreCase)
            );
        }

        var normalizedLogins = twitchLogins
            .Where(l => !string.IsNullOrWhiteSpace(l))
            .Select(l => l.Trim().ToLowerInvariant())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(l => l, StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (normalizedLogins.Count == 0)
        {
            return new TwitchLiveStatusResult(
                IsConfigured: true,
                LiveLogins: new HashSet<string>(StringComparer.OrdinalIgnoreCase),
                SyncedAtUtc: DateTime.UtcNow,
                LiveStreams: new Dictionary<string, TwitchLiveStreamInfo>(StringComparer.OrdinalIgnoreCase)
            );
        }

        var cacheKey = $"Twitch:LiveStreams:{string.Join(',', normalizedLogins)}";
        if (_cache.TryGetValue(cacheKey, out TwitchLiveStatusResult? cached) && cached is not null)
        {
            return cached;
        }

        try
        {
            var liveLogins = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var liveStreams = new Dictionary<string, TwitchLiveStreamInfo>(StringComparer.OrdinalIgnoreCase);

            foreach (var batch in normalizedLogins.Chunk(MaxLoginsPerRequest))
            {
                var batchLive = await QueryHelixStreamsBatchAsync(batch, opts, ct);
                foreach (var stream in batchLive)
                {
                    liveLogins.Add(stream.UserLogin);
                    liveStreams[stream.UserLogin] = stream;
                }
            }

            var result = new TwitchLiveStatusResult(
                IsConfigured: true,
                LiveLogins: liveLogins,
                SyncedAtUtc: DateTime.UtcNow,
                LiveStreams: liveStreams
            );

            var cacheSeconds = Math.Clamp(opts.LiveCacheSeconds, 15, 600);
            _cache.Set(cacheKey, result, TimeSpan.FromSeconds(cacheSeconds));
            return result;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Falha ao consultar streams ao vivo na Twitch Helix API. Retornando fallback seguro.");
            return new TwitchLiveStatusResult(
                IsConfigured: true,
                LiveLogins: new HashSet<string>(StringComparer.OrdinalIgnoreCase),
                SyncedAtUtc: DateTime.UtcNow,
                LiveStreams: new Dictionary<string, TwitchLiveStreamInfo>(StringComparer.OrdinalIgnoreCase)
            );
        }
    }

    private async Task<IReadOnlyList<TwitchLiveStreamInfo>> QueryHelixStreamsBatchAsync(
        string[] logins,
        TwitchOptions opts,
        CancellationToken ct)
    {
        var token = await GetAppAccessTokenAsync(opts, forceRefresh: false, ct);
        if (string.IsNullOrWhiteSpace(token))
        {
            return [];
        }

        var response = await SendHelixStreamsRequestAsync(logins, opts.ClientId, token, ct);
        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            response.Dispose();
            token = await GetAppAccessTokenAsync(opts, forceRefresh: true, ct);
            if (string.IsNullOrWhiteSpace(token))
            {
                return [];
            }

            response = await SendHelixStreamsRequestAsync(logins, opts.ClientId, token, ct);
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("Twitch Helix /streams retornou status HTTP {StatusCode}.", (int)response.StatusCode);
                return [];
            }

            var json = await response.Content.ReadAsStringAsync(ct);
            var payload = JsonSerializer.Deserialize<HelixStreamsResponse>(json);
            if (payload?.Data is null || payload.Data.Count == 0)
            {
                return [];
            }

            return payload.Data
                .Where(s => string.Equals(s.Type, "live", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(s.UserLogin))
                .Select(s => new TwitchLiveStreamInfo(
                    UserLogin: s.UserLogin!.Trim().ToLowerInvariant(),
                    Title: string.IsNullOrWhiteSpace(s.Title) ? null : s.Title.Trim(),
                    GameName: string.IsNullOrWhiteSpace(s.GameName) ? null : s.GameName.Trim(),
                    ViewerCount: s.ViewerCount,
                    StartedAtUtc: s.StartedAt.HasValue
                        ? DateTime.SpecifyKind(s.StartedAt.Value.ToUniversalTime(), DateTimeKind.Utc)
                        : null
                ))
                .DistinctBy(s => s.UserLogin, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
    }

    private async Task<HttpResponseMessage> SendHelixStreamsRequestAsync(
        string[] logins,
        string clientId,
        string accessToken,
        CancellationToken ct)
    {
        var queryString = string.Join("&", logins.Select(l => $"user_login={Uri.EscapeDataString(l)}"));
        using var request = new HttpRequestMessage(HttpMethod.Get, $"{HelixStreamsUrl}?{queryString}");
        request.Headers.Add("Client-Id", clientId);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return await _httpClient.SendAsync(request, ct);
    }

    private async Task<string?> GetAppAccessTokenAsync(TwitchOptions opts, bool forceRefresh, CancellationToken ct)
    {
        if (!forceRefresh && _cache.TryGetValue(AppTokenCacheKey, out string? cachedToken) && !string.IsNullOrWhiteSpace(cachedToken))
        {
            return cachedToken;
        }

        await _tokenLock.WaitAsync(ct);
        try
        {
            if (!forceRefresh && _cache.TryGetValue(AppTokenCacheKey, out cachedToken) && !string.IsNullOrWhiteSpace(cachedToken))
            {
                return cachedToken;
            }

            if (forceRefresh)
            {
                _cache.Remove(AppTokenCacheKey);
            }

            using var content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["client_id"] = opts.ClientId.Trim(),
                ["client_secret"] = opts.ClientSecret.Trim(),
                ["grant_type"] = "client_credentials"
            });

            using var response = await _httpClient.PostAsync(OAuthTokenUrl, content, ct);
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("Falha ao obter App Access Token da Twitch. Status HTTP {StatusCode}.", (int)response.StatusCode);
                return null;
            }

            var json = await response.Content.ReadAsStringAsync(ct);
            var tokenPayload = JsonSerializer.Deserialize<TwitchTokenResponse>(json);
            if (tokenPayload is null || string.IsNullOrWhiteSpace(tokenPayload.AccessToken))
            {
                return null;
            }

            var ttlSeconds = Math.Max(60, tokenPayload.ExpiresIn - 120);
            _cache.Set(AppTokenCacheKey, tokenPayload.AccessToken, TimeSpan.FromSeconds(ttlSeconds));
            return tokenPayload.AccessToken;
        }
        finally
        {
            _tokenLock.Release();
        }
    }

    private sealed class TwitchTokenResponse
    {
        [JsonPropertyName("access_token")]
        public string? AccessToken { get; set; }

        [JsonPropertyName("expires_in")]
        public int ExpiresIn { get; set; }
    }

    private sealed class HelixStreamsResponse
    {
        [JsonPropertyName("data")]
        public List<HelixStreamItem>? Data { get; set; }
    }

    private sealed class HelixStreamItem
    {
        [JsonPropertyName("user_login")]
        public string? UserLogin { get; set; }

        [JsonPropertyName("type")]
        public string? Type { get; set; }

        [JsonPropertyName("title")]
        public string? Title { get; set; }

        [JsonPropertyName("game_name")]
        public string? GameName { get; set; }

        [JsonPropertyName("viewer_count")]
        public int? ViewerCount { get; set; }

        [JsonPropertyName("started_at")]
        public DateTime? StartedAt { get; set; }
    }
}
