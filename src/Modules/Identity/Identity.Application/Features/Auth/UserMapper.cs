using Identity.Contracts.Auth;
using Identity.Contracts.Preferences;
using Identity.Domain.Entities;

namespace Identity.Application.Features.Auth;

public static class UserMapper
{
    public static CurrentUserProfileDto ToCurrentUserProfileDto(this User user, bool isRootOwner = false)
    {
        return new CurrentUserProfileDto(
            user.Id,
            user.Email,
            user.DisplayName,
            user.Role.ToString(),
            user.SteamId?.ToString(),
            user.IsSteamLocked,
            user.DotaRankTier,
            user.DotaLeaderboardRank,
            user.DotaPersonaName,
            user.DotaAvatarUrl,
            user.Roles.Select(r => r.ToString()).ToList(),
            user.PreferredRole?.ToString(),
            new GeneralPreferencesDto(user.Preferences?.PreferredLandingPage ?? "Player"),
            isRootOwner,
            user.TwitchLogin,
            User.BuildTwitchChannelUrl(user.TwitchLogin),
            user.ShowInTsurusLive
        );
    }

    public static AuthSessionDto ToAuthSessionDto(
        this User user,
        string token,
        DateTime expiresAtUtc,
        bool isRootOwner = false,
        string? refreshToken = null,
        DateTime? refreshTokenExpiresAtUtc = null)
    {
        return new AuthSessionDto(
            token,
            expiresAtUtc,
            user.ToCurrentUserProfileDto(isRootOwner),
            refreshToken,
            refreshTokenExpiresAtUtc
        );
    }

    public static SteamLinkStatusDto ToSteamLinkStatusDto(this User user)
    {
        return new SteamLinkStatusDto(
            user.Id,
            user.SteamId?.ToString(),
            user.IsSteamLocked,
            user.DotaRankTier,
            user.DotaLeaderboardRank,
            user.DotaPersonaName,
            user.DotaAvatarUrl
        );
    }

    public static SteamUnlockedEventDto ToSteamUnlockedEventDto(this User user)
    {
        return new SteamUnlockedEventDto(
            user.Id,
            user.SteamId.HasValue && user.SteamId.Value > 0,
            user.IsSteamLocked,
            DateTime.UtcNow
        );
    }

    public static UserRolesDto ToUserRolesDto(this User user)
    {
        return new UserRolesDto(
            user.Id,
            user.Roles.Select(r => r.ToString()).ToList(),
            user.PreferredRole?.ToString()
        );
    }

    public static TwitchLinkStatusDto ToTwitchLinkStatusDto(this User user)
    {
        return new TwitchLinkStatusDto(
            user.Id,
            user.TwitchLogin,
            User.BuildTwitchChannelUrl(user.TwitchLogin),
            user.ShowInTsurusLive
        );
    }
}
