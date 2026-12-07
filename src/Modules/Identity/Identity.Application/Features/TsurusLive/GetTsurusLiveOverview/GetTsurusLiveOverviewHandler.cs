using Identity.Application.Common.Interfaces;
using Identity.Application.Features.Members;
using Identity.Contracts.TsurusLive;
using Identity.Domain.Entities;
using Identity.Domain.Repositories;
using MediatR;

namespace Identity.Application.Features.TsurusLive.GetTsurusLiveOverview;

public class GetTsurusLiveOverviewHandler : IRequestHandler<GetTsurusLiveOverviewQuery, TsurusLiveOverviewDto>
{
    private static readonly TimeSpan LastLiveTouchThrottle = TimeSpan.FromMinutes(5);

    private readonly IUserRepository _userRepository;
    private readonly ITwitchLiveStatusService _twitchLiveStatusService;

    public GetTsurusLiveOverviewHandler(
        IUserRepository userRepository,
        ITwitchLiveStatusService twitchLiveStatusService)
    {
        _userRepository = userRepository;
        _twitchLiveStatusService = twitchLiveStatusService;
    }

    public async Task<TsurusLiveOverviewDto> Handle(GetTsurusLiveOverviewQuery request, CancellationToken ct)
    {
        var activeStreamers = await _userRepository.GetActiveStreamersAsync(ct);
        var visibleStreamers = activeStreamers
            .Where(u => u.ShowInTsurusLive && !string.IsNullOrWhiteSpace(u.TwitchLogin))
            .ToList();

        var logins = visibleStreamers
            .Select(u => u.TwitchLogin!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var liveStatus = await _twitchLiveStatusService.GetLiveLoginsAsync(logins, ct);
        var nowUtc = DateTime.SpecifyKind(liveStatus.SyncedAtUtc.ToUniversalTime(), DateTimeKind.Utc);

        var idsToTouch = new List<Guid>();
        foreach (var u in visibleStreamers)
        {
            if (liveStatus.LiveLogins.Contains(u.TwitchLogin!)
                && (!u.TwitchLastLiveAtUtc.HasValue || (nowUtc - u.TwitchLastLiveAtUtc.Value) >= LastLiveTouchThrottle))
            {
                idsToTouch.Add(u.Id);
            }
        }

        if (idsToTouch.Count > 0)
        {
            await _userRepository.TouchTwitchLastLiveAtAsync(idsToTouch, nowUtc, ct);
        }

        var touchedIds = idsToTouch.ToHashSet();

        var streamers = visibleStreamers
            .Select(u =>
            {
                var login = u.TwitchLogin!;
                var isLive = liveStatus.LiveLogins.Contains(login);
                TwitchLiveStreamInfo? streamInfo = null;
                if (isLive)
                {
                    liveStatus.LiveStreams?.TryGetValue(login, out streamInfo);
                }

                var lastLiveAtUtc = touchedIds.Contains(u.Id)
                    ? nowUtc
                    : u.TwitchLastLiveAtUtc;
                var (steamId, steamProfileUrl, dotaFriendId) = MemberMapper.ExtractSteamInfo(u);

                return new TsurusStreamerDto(
                    UserId: u.Id,
                    DisplayName: u.DisplayName,
                    PersonaName: u.DotaPersonaName,
                    AvatarUrl: u.DotaAvatarUrl,
                    SteamId: steamId,
                    SteamProfileUrl: steamProfileUrl,
                    DotaFriendId: dotaFriendId,
                    TwitchLogin: login,
                    TwitchChannelUrl: User.BuildTwitchChannelUrl(login) ?? $"https://www.twitch.tv/{login}",
                    IsLive: isLive,
                    StreamTitle: isLive ? streamInfo?.Title : null,
                    GameName: isLive ? streamInfo?.GameName : null,
                    ViewerCount: isLive ? streamInfo?.ViewerCount : null,
                    StartedAtUtc: isLive ? streamInfo?.StartedAtUtc : null,
                    LastLiveAtUtc: lastLiveAtUtc
                );
            })
            .OrderByDescending(s => s.IsLive)
            .ThenByDescending(s => s.LastLiveAtUtc.HasValue)
            .ThenByDescending(s => s.LastLiveAtUtc)
            .ThenBy(s => s.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var liveNow = streamers
            .Where(s => s.IsLive)
            .ToList();

        return new TsurusLiveOverviewDto(
            IsLiveStatusConfigured: liveStatus.IsConfigured,
            SyncedAtUtc: liveStatus.SyncedAtUtc,
            LiveCount: liveNow.Count,
            TotalStreamers: streamers.Count,
            LiveNow: liveNow,
            Streamers: streamers
        );
    }
}
