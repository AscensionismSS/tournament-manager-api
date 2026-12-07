using System.Text.RegularExpressions;
using BuildingBlocks.Domain;
using Identity.Domain.Enums;

namespace Identity.Domain.Entities;

public partial class User
{
    private static readonly HashSet<string> ReservedTwitchPaths = new(StringComparer.OrdinalIgnoreCase)
    {
        "directory", "videos", "settings", "downloads", "jobs", "p", "login", "signup",
        "search", "following", "subscriptions", "wallet", "inventory", "drops", "turbo",
        "moderator", "popout", "u", "clips", "about", "schedule", "chat", "embed",
        "store", "prime", "bits", "friends", "messages", "whisper", "whispers",
        "broadcast", "dashboard", "creator", "team", "teams", "products", "legal",
        "security", "help", "support", "api", "oauth2", "activate", "redeem", "gifts"
    };

    public static bool IsValidSteamId64(ulong steamId) =>
        steamId > SteamId64Base && steamId <= MaxSteamId64;

    public void LinkSteamAccount(
        ulong steamId,
        string personaName,
        string? avatarUrl = null,
        int? rankTier = null,
        int? leaderboardRank = null)
    {
        if (!IsValidSteamId64(steamId))
            throw new DomainException("SteamID inválido.");

        if (IsSteamLocked)
            throw new DomainException("A conta Steam já está vinculada e bloqueada. Solicite a um administrador para alterá-la.");

        SteamId = steamId;
        IsSteamLocked = true;
        DotaPersonaName = personaName?.Trim();
        DotaAvatarUrl = avatarUrl?.Trim();
        DotaRankTier = rankTier;
        DotaLeaderboardRank = leaderboardRank;
        LastDotaSyncAtUtc = DateTime.UtcNow;
    }

    public void UnlockSteam(User adminUser, bool isTargetRootOwner = false)
    {
        if (adminUser.Role != UserRole.SuperAdmin)
            throw new DomainException("Apenas o SuperAdmin pode desbloquear a vinculação da Steam.");

        if (isTargetRootOwner && adminUser.Id != Id)
            throw new DomainException("A conta Steam do proprietário raiz (AdminSeed) só pode ser desbloqueada pelo próprio proprietário.");

        IsSteamLocked = false;
        SteamId = null;
        DotaRankTier = null;
        DotaLeaderboardRank = null;
        DotaPersonaName = null;
        DotaAvatarUrl = null;
        LastDotaSyncAtUtc = null;
    }

    public void UpdateDotaProfile(
        string personaName,
        string? avatarUrl = null,
        int? rankTier = null,
        int? leaderboardRank = null)
    {
        if (!SteamId.HasValue)
            throw new DomainException("Nenhuma conta Steam vinculada para atualizar dados.");

        DotaPersonaName = personaName?.Trim();
        DotaAvatarUrl = avatarUrl?.Trim();
        DotaRankTier = rankTier;
        DotaLeaderboardRank = leaderboardRank;
        LastDotaSyncAtUtc = DateTime.UtcNow;
    }

    public static string? BuildTwitchChannelUrl(string? twitchLogin) =>
        string.IsNullOrWhiteSpace(twitchLogin) ? null : $"https://www.twitch.tv/{twitchLogin}";

    public static string? NormalizeTwitchLogin(string? rawChannel)
    {
        if (string.IsNullOrWhiteSpace(rawChannel))
        {
            return null;
        }

        if (rawChannel.Length > 256 || rawChannel.Any(char.IsControl))
        {
            throw new DomainException("Canal da Twitch inválido. Informe apenas o nome do canal ou o link completo da Twitch (ex: https://www.twitch.tv/seucanal).");
        }

        var trimmed = rawChannel.Trim();
        if (trimmed.StartsWith('@'))
        {
            trimmed = trimmed[1..].Trim();
        }

        if (string.IsNullOrWhiteSpace(trimmed))
        {
            return null;
        }

        string candidate = trimmed;

        bool looksLikeUrl = trimmed.Contains("://", StringComparison.Ordinal)
            || trimmed.StartsWith("twitch.tv/", StringComparison.OrdinalIgnoreCase)
            || trimmed.StartsWith("www.twitch.tv/", StringComparison.OrdinalIgnoreCase)
            || trimmed.StartsWith("m.twitch.tv/", StringComparison.OrdinalIgnoreCase);

        if (looksLikeUrl)
        {
            var urlToParse = trimmed.Contains("://", StringComparison.Ordinal) ? trimmed : $"https://{trimmed}";
            if (!Uri.TryCreate(urlToParse, UriKind.Absolute, out var uri))
            {
                throw new DomainException("Canal da Twitch inválido. Informe apenas o nome do canal ou o link completo da Twitch (ex: https://www.twitch.tv/seucanal).");
            }

            if (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp)
            {
                throw new DomainException("O link informado deve usar protocolo HTTP/HTTPS válido da Twitch.");
            }

            if (!string.IsNullOrEmpty(uri.UserInfo) || !uri.IsDefaultPort)
            {
                throw new DomainException("Link da Twitch inválido.");
            }

            if (!uri.Host.Equals("twitch.tv", StringComparison.OrdinalIgnoreCase)
                && !uri.Host.Equals("www.twitch.tv", StringComparison.OrdinalIgnoreCase)
                && !uri.Host.Equals("m.twitch.tv", StringComparison.OrdinalIgnoreCase))
            {
                throw new DomainException("O link informado deve pertencer ao domínio twitch.tv.");
            }

            var segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (segments.Length == 0)
            {
                throw new DomainException("Canal da Twitch inválido. Informe apenas o nome do canal ou o link completo da Twitch (ex: https://www.twitch.tv/seucanal).");
            }

            candidate = segments[0];
        }

        var normalized = candidate.Trim().ToLowerInvariant();
        if (ReservedTwitchPaths.Contains(normalized)
            || !Regex.IsMatch(normalized, TwitchLoginPattern, RegexOptions.None, TimeSpan.FromMilliseconds(100)))
        {
            throw new DomainException("Canal da Twitch inválido. Informe apenas o nome do canal ou o link completo da Twitch (ex: https://www.twitch.tv/seucanal).");
        }

        return normalized;
    }

    public void UpdateTwitchChannel(string? channelOrUrl, bool? showInTsurusLive = null)
    {
        var normalized = NormalizeTwitchLogin(channelOrUrl);
        if (normalized is null)
        {
            ClearTwitchChannel();
            return;
        }

        var wasUnlinked = string.IsNullOrWhiteSpace(TwitchLogin);
        if (!string.Equals(TwitchLogin, normalized, StringComparison.OrdinalIgnoreCase))
        {
            TwitchLastLiveAtUtc = null;
        }

        if (wasUnlinked)
        {
            ShowInTsurusLive = showInTsurusLive ?? true;
        }
        else if (showInTsurusLive.HasValue)
        {
            ShowInTsurusLive = showInTsurusLive.Value;
        }

        TwitchLogin = normalized;
    }

    public void ClearTwitchChannel()
    {
        TwitchLogin = null;
        TwitchLastLiveAtUtc = null;
        ShowInTsurusLive = true;
    }

    public void MarkTwitchLiveDetected(DateTime utcNow)
    {
        TwitchLastLiveAtUtc = DateTime.SpecifyKind(utcNow.ToUniversalTime(), DateTimeKind.Utc);
    }
}
