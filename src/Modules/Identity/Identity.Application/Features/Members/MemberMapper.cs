using Identity.Application.Common.Security;
using Identity.Contracts.Members;
using Identity.Domain.Entities;

namespace Identity.Application.Features.Members;

public static class MemberMapper
{
    private const ulong SteamIdOffset = 76561197960265728UL;

    public static PublicMemberDto ToPublicMemberDto(this User user)
    {
        var (steamIdStr, steamProfileUrl, dotaFriendId) = ExtractSteamInfo(user);

        return new PublicMemberDto(
            UserId: user.Id,
            DisplayName: user.DisplayName,
            PersonaName: user.DotaPersonaName,
            AvatarUrl: user.DotaAvatarUrl,
            SteamId: steamIdStr,
            SteamProfileUrl: steamProfileUrl,
            DotaFriendId: dotaFriendId,
            RankTier: user.DotaRankTier,
            LeaderboardRank: user.DotaLeaderboardRank,
            Roles: user.Roles.Select(r => r.ToString()).ToList(),
            PreferredRole: user.PreferredRole?.ToString(),
            TwitchLogin: user.TwitchLogin,
            TwitchChannelUrl: User.BuildTwitchChannelUrl(user.TwitchLogin)
        );
    }

    public static AdminMemberDto ToAdminMemberDto(this User user, bool isRootOwner = false, bool maskEmail = true)
    {
        var (steamIdStr, steamProfileUrl, dotaFriendId) = ExtractSteamInfo(user);

        return new AdminMemberDto(
            UserId: user.Id,
            Email: maskEmail ? EmailMasker.Mask(user.Email) : user.Email,
            DisplayName: user.DisplayName,
            PersonaName: user.DotaPersonaName,
            AvatarUrl: user.DotaAvatarUrl,
            SteamId: steamIdStr,
            SteamProfileUrl: steamProfileUrl,
            DotaFriendId: dotaFriendId,
            RankTier: user.DotaRankTier,
            LeaderboardRank: user.DotaLeaderboardRank,
            Roles: user.Roles.Select(r => r.ToString()).ToList(),
            PreferredRole: user.PreferredRole?.ToString(),
            Role: user.Role.ToString(),
            IsSteamLocked: user.IsSteamLocked,
            IsActive: user.IsActive,
            StatusReason: user.StatusReason,
            IsTournamentEligible: user.IsTournamentEligible,
            IsRootOwner: isRootOwner
        );
    }

    public static MemberDto ToMemberDto(this User user, bool includeSensitiveData = true, bool isRootOwner = false, bool maskEmail = true)
    {
        var (steamIdStr, steamProfileUrl, dotaFriendId) = ExtractSteamInfo(user);

        return new MemberDto(
            UserId: user.Id,
            Email: includeSensitiveData
                ? (maskEmail ? EmailMasker.Mask(user.Email) : user.Email)
                : string.Empty,
            DisplayName: user.DisplayName,
            PersonaName: user.DotaPersonaName,
            AvatarUrl: user.DotaAvatarUrl,
            SteamId: steamIdStr,
            SteamProfileUrl: steamProfileUrl,
            DotaFriendId: dotaFriendId,
            RankTier: user.DotaRankTier,
            LeaderboardRank: user.DotaLeaderboardRank,
            Roles: user.Roles.Select(r => r.ToString()).ToList(),
            PreferredRole: user.PreferredRole?.ToString(),
            Role: user.Role.ToString(),
            IsSteamLocked: user.IsSteamLocked,
            IsActive: user.IsActive,
            StatusReason: includeSensitiveData ? user.StatusReason : null,
            IsTournamentEligible: user.IsTournamentEligible,
            IsRootOwner: isRootOwner,
            TwitchLogin: user.TwitchLogin,
            TwitchChannelUrl: User.BuildTwitchChannelUrl(user.TwitchLogin)
        );
    }

    internal static (string? SteamIdStr, string? SteamProfileUrl, string? DotaFriendId) ExtractSteamInfo(User user)
    {
        if (!user.SteamId.HasValue || user.SteamId.Value == 0)
        {
            return (null, null, null);
        }

        ulong steam64 = user.SteamId.Value;
        string steamIdStr = steam64.ToString();
        string steamProfileUrl = $"https://steamcommunity.com/profiles/{steam64}";
        string? dotaFriendId = null;

        if (User.IsValidSteamId64(steam64))
        {
            uint friendId = (uint)(steam64 - SteamIdOffset);
            dotaFriendId = friendId.ToString();
        }
        else if (steam64 <= uint.MaxValue)
        {
            dotaFriendId = steam64.ToString();
        }

        return (steamIdStr, steamProfileUrl, dotaFriendId);
    }
}
