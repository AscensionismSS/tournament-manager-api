using System.Net;
using System.Text;
using BuildingBlocks.Domain;
using Identity.Application.Common.Interfaces;
using Identity.Application.Features.Auth;
using Identity.Application.Features.Auth.AdminClearTwitchChannel;
using Identity.Application.Features.Auth.UpdateTwitchChannel;
using Identity.Application.Features.Members;
using Identity.Application.Features.TsurusLive.GetTsurusLiveOverview;
using Identity.Domain.Entities;
using Identity.Domain.Enums;
using Identity.Infrastructure.ExternalServices;
using Identity.Infrastructure.Repositories;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace Tournaments.UnitTests;

public class TsurusLiveFeatureTests
{
    [Theory]
    [InlineData("gaules", "gaules")]
    [InlineData("  Gaules_BR  ", "gaules_br")]
    [InlineData("@Tsurus_TV", "tsurus_tv")]
    [InlineData("twitch.tv/tsurus_tv", "tsurus_tv")]
    [InlineData("www.twitch.tv/TsurusCup/", "tsuruscup")]
    [InlineData("https://www.twitch.tv/player_one?referrer=raid", "player_one")]
    [InlineData("https://m.twitch.tv/mobile_streamer/about", "mobile_streamer")]
    public void User_NormalizeTwitchLogin_ValidInputs_ReturnsNormalizedLogin(string rawInput, string expected)
    {
        var normalized = User.NormalizeTwitchLogin(rawInput);

        Assert.Equal(expected, normalized);
        Assert.Equal($"https://www.twitch.tv/{expected}", User.BuildTwitchChannelUrl(normalized));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("@")]
    public void User_NormalizeTwitchLogin_EmptyInputs_ReturnsNull(string? rawInput)
    {
        var normalized = User.NormalizeTwitchLogin(rawInput);

        Assert.Null(normalized);
        Assert.Null(User.BuildTwitchChannelUrl(normalized));
    }

    [Theory]
    [InlineData("ab")]
    [InlineData("abcdefghijklmnopqrstuvwxyz12")] // 28 chars
    [InlineData("_leading_underscore")]
    [InlineData("nick-com-hifen")]
    [InlineData("nick com espaco")]
    [InlineData("gaules\n")]
    [InlineData("https://youtube.com/@gaules")]
    [InlineData("ftp://twitch.tv/gaules")]
    [InlineData("javascript://twitch.tv/gaules")]
    [InlineData("https://evil.com@twitch.tv/gaules")]
    [InlineData("https://twitch.tv:8443/gaules")]
    [InlineData("https://twitch.tv/")]
    [InlineData("https://www.twitch.tv/directory")]
    [InlineData("https://www.twitch.tv/videos")]
    [InlineData("https://www.twitch.tv/settings")]
    [InlineData("https://www.twitch.tv/about")]
    public void User_NormalizeTwitchLogin_InvalidInputs_ThrowsDomainException(string rawInput)
    {
        Assert.Throws<DomainException>(() => User.NormalizeTwitchLogin(rawInput));
    }

    [Fact]
    public void User_NormalizeTwitchLogin_ExceedingMaxInputLength_ThrowsDomainException()
    {
        var oversized = "https://www.twitch.tv/" + new string('a', 250);
        Assert.Throws<DomainException>(() => User.NormalizeTwitchLogin(oversized));
    }

    [Fact]
    public void User_UpdateAndClearTwitchChannel_UpdatesAndClearsState()
    {
        var user = CreateTestUser("streamer1");

        user.UpdateTwitchChannel("https://www.twitch.tv/StreamerUm");
        Assert.Equal("streamerum", user.TwitchLogin);

        user.ClearTwitchChannel();
        Assert.Null(user.TwitchLogin);

        var profileDto = user.ToCurrentUserProfileDto();
        Assert.Null(profileDto.TwitchLogin);
        Assert.Null(profileDto.TwitchChannelUrl);
        Assert.False(profileDto.IsTwitchLinked);
    }

    [Fact]
    public async Task UpdateTwitchChannelHandler_LinkUpdateUnlinkAndDuplicateCheck_BehavesCorrectly()
    {
        var repo = new InMemoryUserRepository();
        var userA = CreateTestUser("Alpha");
        var userB = CreateTestUser("Beta");
        await repo.AddAsync(userA);
        await repo.AddAsync(userB);

        var handlerA = new UpdateTwitchChannelHandler(repo, new FakeCurrentUserService(userA.Id));

        // 1. Vincular com URL (default ShowInTsurusLive = true)
        var linkResult = await handlerA.Handle(new UpdateTwitchChannelCommand("https://www.twitch.tv/CanalAlpha"), CancellationToken.None);
        Assert.True(linkResult.IsSuccess);
        Assert.Equal("canalalpha", linkResult.Value!.TwitchLogin);
        Assert.Equal("https://www.twitch.tv/canalalpha", linkResult.Value.TwitchChannelUrl);
        Assert.True(linkResult.Value.IsTwitchLinked);
        Assert.True(linkResult.Value.ShowInTsurusLive);

        // 2. Desabilitar listagem no Tsurus Live e re-salvar mesmo canal com null (deve preservar false)
        var hideResult = await handlerA.Handle(new UpdateTwitchChannelCommand("@canalalpha", ShowInTsurusLive: false), CancellationToken.None);
        Assert.True(hideResult.IsSuccess);
        Assert.False(hideResult.Value!.ShowInTsurusLive);

        var preserveResult = await handlerA.Handle(new UpdateTwitchChannelCommand("canalalpha", ShowInTsurusLive: null), CancellationToken.None);
        Assert.True(preserveResult.IsSuccess);
        Assert.False(preserveResult.Value!.ShowInTsurusLive);

        // 3. Outro usuário tentando vincular o mesmo canal (por nick puro ou URL) deve falhar
        var handlerB = new UpdateTwitchChannelHandler(repo, new FakeCurrentUserService(userB.Id));
        var duplicateByNick = await handlerB.Handle(new UpdateTwitchChannelCommand("canalalpha"), CancellationToken.None);
        Assert.False(duplicateByNick.IsSuccess);
        Assert.Contains("outro membro", duplicateByNick.Error, StringComparison.OrdinalIgnoreCase);

        var duplicateByUrl = await handlerB.Handle(new UpdateTwitchChannelCommand("https://www.twitch.tv/CanalAlpha"), CancellationToken.None);
        Assert.False(duplicateByUrl.IsSuccess);
        Assert.Contains("outro membro", duplicateByUrl.Error, StringComparison.OrdinalIgnoreCase);

        // 4. Desvincular enviando null deve limpar login, lastLive e resetar ShowInTsurusLive = true
        userA.MarkTwitchLiveDetected(DateTime.UtcNow);
        var unlinkResult = await handlerA.Handle(new UpdateTwitchChannelCommand(null), CancellationToken.None);
        Assert.True(unlinkResult.IsSuccess);
        Assert.Null(unlinkResult.Value!.TwitchLogin);
        Assert.False(unlinkResult.Value.IsTwitchLinked);
        Assert.True(unlinkResult.Value.ShowInTsurusLive);
        Assert.Null(userA.TwitchLastLiveAtUtc);

        // 5. Após desvincular, usuário B pode vincular o canal
        var linkB = await handlerB.Handle(new UpdateTwitchChannelCommand("canalalpha"), CancellationToken.None);
        Assert.True(linkB.IsSuccess);
        Assert.Equal("canalalpha", linkB.Value!.TwitchLogin);
    }

    [Fact]
    public async Task AdminClearTwitchChannelHandler_ClearsTargetUserTwitch()
    {
        var repo = new InMemoryUserRepository();
        var admin = CreateTestUser("AdminUser", UserRole.TournamentAdmin);
        var target = CreateTestUser("TargetPlayer");
        target.UpdateTwitchChannel("target_stream");
        await repo.AddAsync(admin);
        await repo.AddAsync(target);

        var handler = new AdminClearTwitchChannelHandler(repo, new FakeCurrentUserService(admin.Id, admin.Role.ToString()));
        var result = await handler.Handle(new AdminClearTwitchChannelCommand(target.Id), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.False(result.Value!.IsTwitchLinked);
        Assert.Null(target.TwitchLogin);
    }

    [Fact]
    public async Task GetTsurusLiveOverviewHandler_OrdersLiveFirstThenAlphabeticalAndExcludesInactive()
    {
        var repo = new InMemoryUserRepository();
        var admin = CreateTestUser("AdminMod", UserRole.SuperAdmin);

        var zedLive = CreateTestUser("ZedPlayer");
        zedLive.LinkSteamAccount(76561198000000001UL, "ZedDota", "https://cdn.dota/zed.png", 62, 150);
        zedLive.SetRoles([DotaRole.Mid], DotaRole.Mid);
        zedLive.UpdateTwitchChannel("zed_tv");

        var alphaOff = CreateTestUser("AlphaPlayer");
        alphaOff.LinkSteamAccount(76561198000000002UL, "AlphaDota", "https://cdn.dota/alpha.png", 54, null);
        alphaOff.SetRoles([DotaRole.Carry], DotaRole.Carry);
        alphaOff.UpdateTwitchChannel("alpha_tv");
        alphaOff.MarkTwitchLiveDetected(new DateTime(2026, 12, 6, 2, 0, 0, DateTimeKind.Utc));

        var charlieOffNeverLive = CreateTestUser("CharliePlayer");
        charlieOffNeverLive.UpdateTwitchChannel("charlie_tv");

        var hiddenLive = CreateTestUser("HiddenPlayer");
        hiddenLive.UpdateTwitchChannel("hidden_tv", showInTsurusLive: false);

        var betaLive = CreateTestUser("BetaPlayer");
        betaLive.UpdateTwitchChannel("beta_tv");

        var inactiveStreamer = CreateTestUser("InactivePlayer");
        inactiveStreamer.UpdateTwitchChannel("inactive_tv");
        inactiveStreamer.SetActive(false, "Inativo", admin);

        var noTwitchPlayer = CreateTestUser("NoTwitchPlayer");

        await repo.AddAsync(zedLive);
        await repo.AddAsync(alphaOff);
        await repo.AddAsync(charlieOffNeverLive);
        await repo.AddAsync(hiddenLive);
        await repo.AddAsync(betaLive);
        await repo.AddAsync(inactiveStreamer);
        await repo.AddAsync(noTwitchPlayer);

        var syncedAt = new DateTime(2026, 12, 6, 3, 0, 0, DateTimeKind.Utc);
        var zedStartedAt = new DateTime(2026, 12, 6, 1, 30, 0, DateTimeKind.Utc);
        var fakeTwitchService = new FakeTwitchLiveStatusService(
            new TwitchLiveStatusResult(
                IsConfigured: true,
                LiveLogins: new HashSet<string>(["zed_tv", "beta_tv", "hidden_tv"], StringComparer.OrdinalIgnoreCase),
                SyncedAtUtc: syncedAt,
                LiveStreams: new Dictionary<string, TwitchLiveStreamInfo>(StringComparer.OrdinalIgnoreCase)
                {
                    ["zed_tv"] = new TwitchLiveStreamInfo(
                        UserLogin: "zed_tv",
                        Title: "Treino Tsurus Cup",
                        GameName: "Dota 2",
                        ViewerCount: 142,
                        StartedAtUtc: zedStartedAt)
                }));

        var handler = new GetTsurusLiveOverviewHandler(repo, fakeTwitchService);
        var overview = await handler.Handle(new GetTsurusLiveOverviewQuery(), CancellationToken.None);

        Assert.True(overview.IsLiveStatusConfigured);
        Assert.Equal(syncedAt, overview.SyncedAtUtc);
        Assert.Equal(2, overview.LiveCount);
        Assert.Equal(4, overview.TotalStreamers);

        Assert.Equal(2, overview.LiveNow.Count);
        Assert.Equal("BetaPlayer", overview.LiveNow[0].DisplayName);
        Assert.Equal("ZedPlayer", overview.LiveNow[1].DisplayName);

        Assert.Equal(4, overview.Streamers.Count);
        Assert.Equal("BetaPlayer", overview.Streamers[0].DisplayName);
        Assert.True(overview.Streamers[0].IsLive);
        Assert.Null(overview.Streamers[0].SteamId);
        Assert.Null(overview.Streamers[0].SteamProfileUrl);
        Assert.Null(overview.Streamers[0].DotaFriendId);
        Assert.Equal(syncedAt, overview.Streamers[0].LastLiveAtUtc);
        Assert.Equal("ZedPlayer", overview.Streamers[1].DisplayName);
        Assert.True(overview.Streamers[1].IsLive);
        Assert.Equal("ZedDota", overview.Streamers[1].PersonaName);
        Assert.Equal("https://cdn.dota/zed.png", overview.Streamers[1].AvatarUrl);
        Assert.Equal("76561198000000001", overview.Streamers[1].SteamId);
        Assert.Equal("https://steamcommunity.com/profiles/76561198000000001", overview.Streamers[1].SteamProfileUrl);
        Assert.Equal("39734273", overview.Streamers[1].DotaFriendId);
        Assert.Equal("https://www.twitch.tv/zed_tv", overview.Streamers[1].TwitchChannelUrl);
        Assert.Equal("Treino Tsurus Cup", overview.Streamers[1].StreamTitle);
        Assert.Equal("Dota 2", overview.Streamers[1].GameName);
        Assert.Equal(142, overview.Streamers[1].ViewerCount);
        Assert.Equal(zedStartedAt, overview.Streamers[1].StartedAtUtc);
        Assert.Equal(syncedAt, overview.Streamers[1].LastLiveAtUtc);
        Assert.Equal("AlphaPlayer", overview.Streamers[2].DisplayName);
        Assert.False(overview.Streamers[2].IsLive);
        Assert.Null(overview.Streamers[2].StreamTitle);
        Assert.Null(overview.Streamers[2].GameName);
        Assert.Null(overview.Streamers[2].ViewerCount);
        Assert.Null(overview.Streamers[2].StartedAtUtc);
        Assert.Equal(new DateTime(2026, 12, 6, 2, 0, 0, DateTimeKind.Utc), overview.Streamers[2].LastLiveAtUtc);
        Assert.Equal("CharliePlayer", overview.Streamers[3].DisplayName);
        Assert.False(overview.Streamers[3].IsLive);
        Assert.Null(overview.Streamers[3].LastLiveAtUtc);

        // PublicMemberDto e MemberDto também expõem TwitchLogin / TwitchChannelUrl
        var publicDto = zedLive.ToPublicMemberDto();
        Assert.Equal("zed_tv", publicDto.TwitchLogin);
        Assert.Equal("https://www.twitch.tv/zed_tv", publicDto.TwitchChannelUrl);

        var memberDto = zedLive.ToMemberDto();
        Assert.Equal("zed_tv", memberDto.TwitchLogin);
        Assert.Equal("https://www.twitch.tv/zed_tv", memberDto.TwitchChannelUrl);

        var offNoTwitchDto = noTwitchPlayer.ToMemberDto();
        Assert.Null(offNoTwitchDto.TwitchLogin);
        Assert.Null(offNoTwitchDto.TwitchChannelUrl);
    }

    [Fact]
    public async Task TwitchHelixLiveStatusService_WithoutCredentials_DegradesGracefully()
    {
        var handler = new StubHttpMessageHandler(_ => throw new InvalidOperationException("Não deve chamar HTTP sem credenciais."));
        var service = CreateTwitchService(handler, clientId: "", clientSecret: "");

        var result = await service.GetLiveLoginsAsync(["gaules"]);

        Assert.False(result.IsConfigured);
        Assert.Empty(result.LiveLogins);
        Assert.Equal(0, handler.CallCount);
    }

    [Fact]
    public async Task TwitchHelixLiveStatusService_WithCredentials_FetchesTokenCachesResultAndRetriesOn401()
    {
        int tokenCalls = 0;
        int streamCalls = 0;

        var handler = new StubHttpMessageHandler(req =>
        {
            if (req.RequestUri!.AbsoluteUri.StartsWith("https://id.twitch.tv/oauth2/token", StringComparison.Ordinal))
            {
                tokenCalls++;
                var tokenJson = $"{{\"access_token\":\"token_{tokenCalls}\",\"expires_in\":3600,\"token_type\":\"bearer\"}}";
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(tokenJson, Encoding.UTF8, "application/json")
                };
            }

            streamCalls++;
            if (streamCalls == 1)
            {
                return new HttpResponseMessage(HttpStatusCode.Unauthorized);
            }

            const string streamsJson = """
            {
              "data": [
                {
                  "user_login": "gaules",
                  "type": "live",
                  "title": "Major Qualifier AO VIVO",
                  "game_name": "Counter-Strike",
                  "viewer_count": 12345,
                  "started_at": "2026-12-06T01:15:00Z"
                },
                {
                  "user_login": "offline_flag",
                  "type": "rerun",
                  "title": "Rerun",
                  "game_name": "Dota 2",
                  "viewer_count": 50,
                  "started_at": "2026-12-05T20:00:00Z"
                }
              ]
            }
            """;
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(streamsJson, Encoding.UTF8, "application/json")
            };
        });

        var service = CreateTwitchService(handler, clientId: "cid", clientSecret: "csec");

        var first = await service.GetLiveLoginsAsync(["gaules", "tsurus"]);
        Assert.True(first.IsConfigured);
        Assert.Single(first.LiveLogins);
        Assert.Contains("gaules", first.LiveLogins);
        Assert.NotNull(first.LiveStreams);
        Assert.True(first.LiveStreams!.TryGetValue("gaules", out var gaulesStream));
        Assert.Equal("Major Qualifier AO VIVO", gaulesStream.Title);
        Assert.Equal("Counter-Strike", gaulesStream.GameName);
        Assert.Equal(12345, gaulesStream.ViewerCount);
        Assert.Equal(new DateTime(2026, 12, 6, 1, 15, 0, DateTimeKind.Utc), gaulesStream.StartedAtUtc);
        Assert.False(first.LiveStreams.ContainsKey("offline_flag"));
        Assert.Equal(2, tokenCalls);
        Assert.Equal(2, streamCalls);

        // Segunda chamada dentro do TTL deve vir do cache sem novas chamadas HTTP
        var second = await service.GetLiveLoginsAsync(["tsurus", "gaules"]);
        Assert.True(second.IsConfigured);
        Assert.Single(second.LiveLogins);
        Assert.NotNull(second.LiveStreams);
        Assert.True(second.LiveStreams!.TryGetValue("gaules", out var cachedStream));
        Assert.Equal("Major Qualifier AO VIVO", cachedStream.Title);
        Assert.Equal(2, tokenCalls);
        Assert.Equal(2, streamCalls);
    }

    [Fact]
    public async Task TwitchHelixLiveStatusService_WhenApiReturns500_DegradesWithoutThrowing()
    {
        var handler = new StubHttpMessageHandler(req =>
        {
            if (req.RequestUri!.AbsoluteUri.StartsWith("https://id.twitch.tv/oauth2/token", StringComparison.Ordinal))
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("""{"access_token":"tok","expires_in":3600}""", Encoding.UTF8, "application/json")
                };
            }

            return new HttpResponseMessage(HttpStatusCode.InternalServerError);
        });

        var service = CreateTwitchService(handler, clientId: "cid", clientSecret: "csec");

        var result = await service.GetLiveLoginsAsync(["gaules"]);

        Assert.True(result.IsConfigured);
        Assert.Empty(result.LiveLogins);
    }

    private static TwitchHelixLiveStatusService CreateTwitchService(
        HttpMessageHandler handler,
        string clientId,
        string clientSecret)
    {
        var httpClient = new HttpClient(handler);
        var cache = new MemoryCache(new MemoryCacheOptions());
        var options = Options.Create(new TwitchOptions
        {
            ClientId = clientId,
            ClientSecret = clientSecret,
            LiveCacheSeconds = 60
        });

        return new TwitchHelixLiveStatusService(
            httpClient,
            cache,
            options,
            NullLogger<TwitchHelixLiveStatusService>.Instance);
    }

    private static User CreateTestUser(string displayName, UserRole role = UserRole.User) =>
        new($"{displayName.ToLowerInvariant()}@test.local", "hashed_password", displayName, role);

    private sealed class FakeCurrentUserService : ICurrentUserService
    {
        public Guid? UserId { get; }
        public string? Email => "test@local";
        public string? Role { get; }
        public bool IsAuthenticated => UserId.HasValue;
        public bool IsSuperAdmin => string.Equals(Role, "SuperAdmin", StringComparison.OrdinalIgnoreCase);
        public bool IsTournamentAdmin => string.Equals(Role, "TournamentAdmin", StringComparison.OrdinalIgnoreCase) || IsSuperAdmin;

        public FakeCurrentUserService(Guid? userId, string role = "User")
        {
            UserId = userId;
            Role = role;
        }
    }

    private sealed class FakeTwitchLiveStatusService : ITwitchLiveStatusService
    {
        private readonly TwitchLiveStatusResult _result;

        public FakeTwitchLiveStatusService(TwitchLiveStatusResult result)
        {
            _result = result;
        }

        public Task<TwitchLiveStatusResult> GetLiveLoginsAsync(IEnumerable<string> twitchLogins, CancellationToken ct = default) =>
            Task.FromResult(_result);
    }

    private sealed class StubHttpMessageHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;
        public int CallCount { get; private set; }

        public StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder)
        {
            _responder = responder;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            CallCount++;
            return Task.FromResult(_responder(request));
        }
    }
}
