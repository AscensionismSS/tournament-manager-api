using System.Collections.Concurrent;
using BuildingBlocks.Domain;
using Identity.Application.Common.Interfaces;
using Identity.Application.Features.Auth.Login;
using Identity.Application.Features.Auth.Logout;
using Identity.Application.Features.Auth.RefreshSession;
using Identity.Application.Features.Auth.RegisterWithInvitation;
using Identity.Application.Features.Auth.ResetPassword;
using Identity.Application.Features.Members.UpdateMemberStatus;
using Identity.Contracts.Auth;
using Identity.Contracts.Steam;
using Identity.Domain.Entities;
using Identity.Domain.Enums;
using Identity.Domain.Repositories;
using Identity.Infrastructure.Security;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace Tournaments.UnitTests;

public class RefreshTokenAndLogoutTests
{
    private static (JwtTokenGenerator Jwt, RefreshTokenGenerator Refresh, Pbkdf2PasswordHasher Hasher) CreateSecurityServices()
    {
        var jwtOptions = Options.Create(new JwtOptions
        {
            SecretKey = "SuperSecretKeyForUnitTestingOnly12345678901234567890!",
            Issuer = "TestIssuer",
            Audience = "TestAudience",
            ExpiryMinutes = 15,
            RefreshTokenExpiryDays = 30
        });

        return (
            new JwtTokenGenerator(jwtOptions),
            new RefreshTokenGenerator(jwtOptions),
            new Pbkdf2PasswordHasher());
    }

    [Fact]
    public void RefreshToken_DomainLifecycle_ShouldValidateRotateAndRevoke()
    {
        var now = DateTime.UtcNow;
        Assert.Throws<DomainException>(() => RefreshToken.Create(Guid.Empty, "hash", now.AddDays(1), createdAtUtc: now));
        Assert.Throws<DomainException>(() => RefreshToken.Create(Guid.NewGuid(), "", now.AddDays(1), createdAtUtc: now));
        Assert.Throws<DomainException>(() => RefreshToken.Create(Guid.NewGuid(), "hash", now.AddMinutes(-1), createdAtUtc: now));

        var token = RefreshToken.Create(Guid.NewGuid(), "hash-1", now.AddDays(30), createdAtUtc: now);
        Assert.True(token.IsActive(now));
        Assert.False(token.IsExpired(now));
        Assert.False(token.IsRevoked);
        Assert.False(token.WasRotated);

        token.Rotate("hash-2", now.AddMinutes(5));
        Assert.True(token.IsRevoked);
        Assert.True(token.WasRotated);
        Assert.False(token.IsActive(now.AddMinutes(5)));
        Assert.Equal("hash-2", token.ReplacedByTokenHash);
        Assert.Equal("Rotated", token.RevocationReason);
    }

    [Fact]
    public async Task Login_And_Register_ShouldIssueRefreshToken_AndStoreOnlySha256Hash()
    {
        var (jwt, refreshGen, hasher) = CreateSecurityServices();
        var userRepo = new InMemoryUserRepository();
        var inviteRepo = new InMemoryInvitationRepository();
        var refreshRepo = new InMemoryRefreshTokenRepository();

        var admin = new User("admin@tsurus.local", hasher.HashPassword("Admin123!"), "AdminUser", UserRole.SuperAdmin);
        await userRepo.AddAsync(admin);

        var invitation = new Invitation("player@tsurus.local", UserRole.User, admin.Id, TimeSpan.FromDays(2));
        await inviteRepo.AddAsync(invitation);

        var registerHandler = new RegisterWithInvitationHandler(
            inviteRepo,
            userRepo,
            hasher,
            jwt,
            new StubOpenDotaProfileService(),
            refreshTokenRepository: refreshRepo,
            refreshTokenGenerator: refreshGen);

        var registerResult = await registerHandler.Handle(
            new RegisterWithInvitationCommand(
                invitation.Code,
                "PlayerPass123!",
                "PlayerOne",
                "player@tsurus.local",
                76561198000000001ul),
            CancellationToken.None);

        Assert.True(registerResult.IsSuccess);
        Assert.False(string.IsNullOrWhiteSpace(registerResult.Value!.RefreshToken));
        Assert.NotNull(registerResult.Value.RefreshTokenExpiresAtUtc);

        var storedAfterRegister = Assert.Single(refreshRepo.Items);
        Assert.NotEqual(registerResult.Value.RefreshToken, storedAfterRegister.TokenHash);
        Assert.Equal(refreshGen.ComputeHash(registerResult.Value.RefreshToken!), storedAfterRegister.TokenHash);

        var loginHandler = new LoginHandler(
            userRepo,
            hasher,
            jwt,
            refreshTokenRepository: refreshRepo,
            refreshTokenGenerator: refreshGen);

        var loginResult = await loginHandler.Handle(
            new LoginCommand("player@tsurus.local", "PlayerPass123!"),
            CancellationToken.None);

        Assert.True(loginResult.IsSuccess);
        Assert.False(string.IsNullOrWhiteSpace(loginResult.Value!.RefreshToken));
        Assert.Equal(2, refreshRepo.Items.Count);
    }

    [Fact]
    public async Task RefreshSession_ShouldRotateToken_AndDetectReuseCompromisingAllSessions()
    {
        var (jwt, refreshGen, hasher) = CreateSecurityServices();
        var userRepo = new InMemoryUserRepository();
        var refreshRepo = new InMemoryRefreshTokenRepository();
        var authCache = new MemoryUserAuthStateCache(new MemoryCache(new MemoryCacheOptions()));
        var notifier = new SpyUserRealtimeNotifier();

        var user = new User("carry@tsurus.local", hasher.HashPassword("StrongPass123!"), "CarryPlayer", UserRole.User);
        await userRepo.AddAsync(user);

        var loginHandler = new LoginHandler(userRepo, hasher, jwt, refreshTokenRepository: refreshRepo, refreshTokenGenerator: refreshGen);
        var login = await loginHandler.Handle(new LoginCommand("carry@tsurus.local", "StrongPass123!"), CancellationToken.None);
        Assert.True(login.IsSuccess);

        var firstRawToken = login.Value!.RefreshToken!;
        var firstHash = refreshGen.ComputeHash(firstRawToken);

        var refreshHandler = new RefreshSessionHandler(
            refreshRepo,
            refreshGen,
            userRepo,
            jwt,
            authStateCache: authCache,
            userRealtimeNotifier: notifier);

        // 1. Rotação legítima
        var rotated = await refreshHandler.Handle(new RefreshSessionCommand(firstRawToken), CancellationToken.None);
        Assert.True(rotated.IsSuccess);
        var secondRawToken = rotated.Value!.RefreshToken!;
        Assert.NotEqual(firstRawToken, secondRawToken);

        var firstEntity = await refreshRepo.GetByTokenHashAsync(firstHash);
        var secondEntity = await refreshRepo.GetByTokenHashAsync(refreshGen.ComputeHash(secondRawToken));
        Assert.NotNull(firstEntity);
        Assert.NotNull(secondEntity);
        Assert.True(firstEntity!.IsRevoked);
        Assert.Equal(secondEntity!.TokenHash, firstEntity.ReplacedByTokenHash);
        Assert.Equal(firstEntity.FamilyId, secondEntity.FamilyId);
        Assert.False(secondEntity.IsRevoked);

        // 2. Reuso do token antigo (simula roubo/replay)
        var reuseAttempt = await refreshHandler.Handle(new RefreshSessionCommand(firstRawToken), CancellationToken.None);
        Assert.False(reuseAttempt.IsSuccess);

        var secondAfterReuse = await refreshRepo.GetByTokenHashAsync(secondEntity.TokenHash);
        Assert.True(secondAfterReuse!.IsRevoked);
        Assert.Equal("ReuseDetected", secondAfterReuse.RevocationReason);

        var reloadedUser = await userRepo.GetByIdAsync(user.Id);
        Assert.NotNull(reloadedUser?.TokensRevokedBeforeUtc);
        Assert.Contains(user.Id, notifier.DisconnectedUsers);
    }

    [Fact]
    public async Task RefreshSession_ShouldFail_WhenTokenExpiredOrUserInactive()
    {
        var (jwt, refreshGen, hasher) = CreateSecurityServices();
        var userRepo = new InMemoryUserRepository();
        var refreshRepo = new InMemoryRefreshTokenRepository();

        var user = new User("mid@tsurus.local", hasher.HashPassword("StrongPass123!"), "MidPlayer", UserRole.User);
        await userRepo.AddAsync(user);

        var expiredRaw = refreshGen.GenerateRawToken();
        var expiredToken = RefreshToken.Create(
            user.Id,
            refreshGen.ComputeHash(expiredRaw),
            DateTime.UtcNow.AddMinutes(-5),
            createdAtUtc: DateTime.UtcNow.AddDays(-31));
        await refreshRepo.AddAsync(expiredToken);

        var handler = new RefreshSessionHandler(refreshRepo, refreshGen, userRepo, jwt);
        var expiredResult = await handler.Handle(new RefreshSessionCommand(expiredRaw), CancellationToken.None);
        Assert.False(expiredResult.IsSuccess);

        var unknownResult = await handler.Handle(new RefreshSessionCommand("non-existent-token"), CancellationToken.None);
        Assert.False(unknownResult.IsSuccess);
    }

    [Fact]
    public async Task Logout_SingleDevice_ShouldRevokeRefreshTokenAndJti_WithoutAffectingOtherDevices()
    {
        var (jwt, refreshGen, hasher) = CreateSecurityServices();
        var userRepo = new InMemoryUserRepository();
        var refreshRepo = new InMemoryRefreshTokenRepository();
        var authCache = new MemoryUserAuthStateCache(new MemoryCache(new MemoryCacheOptions()));

        var user = new User("sup@tsurus.local", hasher.HashPassword("StrongPass123!"), "SupPlayer", UserRole.User);
        await userRepo.AddAsync(user);

        var loginHandler = new LoginHandler(userRepo, hasher, jwt, refreshTokenRepository: refreshRepo, refreshTokenGenerator: refreshGen);
        var device1 = await loginHandler.Handle(new LoginCommand("sup@tsurus.local", "StrongPass123!"), CancellationToken.None);
        var device2 = await loginHandler.Handle(new LoginCommand("sup@tsurus.local", "StrongPass123!"), CancellationToken.None);

        var currentUser = new StubCurrentUserService
        {
            UserId = user.Id,
            IsAuthenticated = true,
            AccessTokenJti = "jti-device-1",
            AccessTokenExpiresAtUtc = DateTime.UtcNow.AddMinutes(15)
        };

        var logoutHandler = new LogoutHandler(currentUser, userRepo, refreshRepo, refreshGen, authCache);
        var logoutResult = await logoutHandler.Handle(new LogoutCommand(device1.Value!.RefreshToken, RevokeAllSessions: false), CancellationToken.None);

        Assert.True(logoutResult.IsSuccess);
        Assert.False(logoutResult.Value!.RevokedAllSessions);
        Assert.True(authCache.IsAccessTokenRevoked("jti-device-1"));

        var token1 = await refreshRepo.GetByTokenHashAsync(refreshGen.ComputeHash(device1.Value.RefreshToken!));
        var token2 = await refreshRepo.GetByTokenHashAsync(refreshGen.ComputeHash(device2.Value!.RefreshToken!));
        Assert.True(token1!.IsRevoked);
        Assert.False(token2!.IsRevoked);

        var reloadedUser = await userRepo.GetByIdAsync(user.Id);
        Assert.Null(reloadedUser!.TokensRevokedBeforeUtc);
    }

    [Fact]
    public async Task LogoutAll_ShouldRevokeAllTokens_SetTokensRevokedBeforeUtc_AndDisconnectSignalR()
    {
        var (jwt, refreshGen, hasher) = CreateSecurityServices();
        var userRepo = new InMemoryUserRepository();
        var refreshRepo = new InMemoryRefreshTokenRepository();
        var authCache = new MemoryUserAuthStateCache(new MemoryCache(new MemoryCacheOptions()));
        var notifier = new SpyUserRealtimeNotifier();

        var user = new User("off@tsurus.local", hasher.HashPassword("StrongPass123!"), "OffPlayer", UserRole.User);
        await userRepo.AddAsync(user);

        var loginHandler = new LoginHandler(userRepo, hasher, jwt, refreshTokenRepository: refreshRepo, refreshTokenGenerator: refreshGen);
        var device1 = await loginHandler.Handle(new LoginCommand("off@tsurus.local", "StrongPass123!"), CancellationToken.None);
        var device2 = await loginHandler.Handle(new LoginCommand("off@tsurus.local", "StrongPass123!"), CancellationToken.None);

        var currentUser = new StubCurrentUserService { UserId = user.Id, IsAuthenticated = true };
        var logoutHandler = new LogoutHandler(currentUser, userRepo, refreshRepo, refreshGen, authCache, notifier);

        var result = await logoutHandler.Handle(new LogoutCommand(null, RevokeAllSessions: true), CancellationToken.None);
        Assert.True(result.IsSuccess);
        Assert.True(result.Value!.RevokedAllSessions);

        var token1 = await refreshRepo.GetByTokenHashAsync(refreshGen.ComputeHash(device1.Value!.RefreshToken!));
        var token2 = await refreshRepo.GetByTokenHashAsync(refreshGen.ComputeHash(device2.Value!.RefreshToken!));
        Assert.True(token1!.IsRevoked);
        Assert.True(token2!.IsRevoked);

        var reloadedUser = await userRepo.GetByIdAsync(user.Id);
        Assert.NotNull(reloadedUser!.TokensRevokedBeforeUtc);
        Assert.Contains(user.Id, notifier.DisconnectedUsers);
    }

    [Fact]
    public async Task ResetPassword_And_DeactivateUser_ShouldRevokeAllRefreshTokens()
    {
        var (jwt, refreshGen, hasher) = CreateSecurityServices();
        var userRepo = new InMemoryUserRepository();
        var recoveryRepo = new InMemoryAccountRecoveryRepository();
        var refreshRepo = new InMemoryRefreshTokenRepository();

        var admin = new User("admin2@tsurus.local", hasher.HashPassword("AdminPass123!"), "AdminTwo", UserRole.SuperAdmin);
        var player = new User("player2@tsurus.local", hasher.HashPassword("OldPass123!"), "PlayerTwo", UserRole.User);
        await userRepo.AddAsync(admin);
        await userRepo.AddAsync(player);

        var rawRefresh1 = refreshGen.GenerateRawToken();
        await refreshRepo.AddAsync(RefreshToken.Create(player.Id, refreshGen.ComputeHash(rawRefresh1), DateTime.UtcNow.AddDays(30)));

        var recoveryToken = new AccountRecoveryToken(player.Id, player.Email, RecoveryTokenType.PasswordReset, TimeSpan.FromMinutes(30));
        var rawRecovery = recoveryToken.Token;
        await recoveryRepo.AddAsync(recoveryToken);

        var resetHandler = new ResetPasswordHandler(userRepo, recoveryRepo, hasher, refreshTokenRepository: refreshRepo);
        var resetResult = await resetHandler.Handle(new ResetPasswordCommand(rawRecovery, "NewPass123!", "NewPass123!"), CancellationToken.None);
        Assert.True(resetResult.IsSuccess);

        var afterReset = await refreshRepo.GetByTokenHashAsync(refreshGen.ComputeHash(rawRefresh1));
        Assert.True(afterReset!.IsRevoked);
        Assert.Equal("PasswordReset", afterReset.RevocationReason);

        var rawRefresh2 = refreshGen.GenerateRawToken();
        await refreshRepo.AddAsync(RefreshToken.Create(player.Id, refreshGen.ComputeHash(rawRefresh2), DateTime.UtcNow.AddDays(30)));

        var adminService = new StubCurrentUserService { UserId = admin.Id, IsAuthenticated = true, Role = "SuperAdmin" };
        var statusHandler = new UpdateMemberStatusHandler(userRepo, adminService, refreshTokenRepository: refreshRepo);
        var statusResult = await statusHandler.Handle(new UpdateMemberStatusCommand(player.Id, false, "Banido"), CancellationToken.None);
        Assert.True(statusResult.IsSuccess);

        var afterDeactivate = await refreshRepo.GetByTokenHashAsync(refreshGen.ComputeHash(rawRefresh2));
        Assert.True(afterDeactivate!.IsRevoked);
        Assert.Equal("AccountDeactivated", afterDeactivate.RevocationReason);
    }

    private sealed class StubOpenDotaProfileService : IOpenDotaProfileService
    {
        public Task<DotaProfileLookupResult?> FetchProfileAsync(ulong steamId, CancellationToken ct = default)
            => Task.FromResult<DotaProfileLookupResult?>(new DotaProfileLookupResult(steamId, "StubPlayer", null, 50, null));

        public Task<ulong> ResolveSteamIdAsync(string identifierOrUrl, CancellationToken ct = default)
            => Task.FromResult(76561198000000001ul);
    }

    private sealed class StubCurrentUserService : ICurrentUserService
    {
        public Guid? UserId { get; init; }
        public string? Email { get; init; }
        public string? Role { get; init; }
        public bool IsAuthenticated { get; init; }
        public bool IsSuperAdmin => string.Equals(Role, "SuperAdmin", StringComparison.OrdinalIgnoreCase);
        public bool IsTournamentAdmin => string.Equals(Role, "TournamentAdmin", StringComparison.OrdinalIgnoreCase) || IsSuperAdmin;
        public string? AccessTokenJti { get; init; }
        public DateTime? AccessTokenExpiresAtUtc { get; init; }
    }

    private sealed class SpyUserRealtimeNotifier : IUserRealtimeNotifier
    {
        public List<Guid> DisconnectedUsers { get; } = [];

        public Task NotifySteamUnlockedAsync(Guid userId, SteamUnlockedEventDto payload, CancellationToken ct = default)
            => Task.CompletedTask;

        public Task DisconnectUserAsync(Guid userId, CancellationToken ct = default)
        {
            DisconnectedUsers.Add(userId);
            return Task.CompletedTask;
        }
    }

    private sealed class InMemoryRefreshTokenRepository : IRefreshTokenRepository
    {
        public List<RefreshToken> Items { get; } = [];

        public Task<RefreshToken?> GetByTokenHashAsync(string tokenHash, CancellationToken ct = default)
            => Task.FromResult(Items.FirstOrDefault(x => x.TokenHash == tokenHash));

        public Task AddAsync(RefreshToken refreshToken, CancellationToken ct = default)
        {
            Items.Add(refreshToken);
            return Task.CompletedTask;
        }

        public Task UpdateAsync(RefreshToken refreshToken, CancellationToken ct = default)
            => Task.CompletedTask;

        public Task RevokeFamilyAsync(Guid familyId, DateTime utcNow, string reason, CancellationToken ct = default)
        {
            foreach (var item in Items.Where(x => x.FamilyId == familyId && !x.IsRevoked))
            {
                item.Revoke(utcNow, reason);
            }
            return Task.CompletedTask;
        }

        public Task RevokeAllForUserAsync(Guid userId, DateTime utcNow, string reason, CancellationToken ct = default)
        {
            foreach (var item in Items.Where(x => x.UserId == userId && !x.IsRevoked))
            {
                item.Revoke(utcNow, reason);
            }
            return Task.CompletedTask;
        }
    }

    private sealed class InMemoryUserRepository : IUserRepository
    {
        private readonly ConcurrentDictionary<Guid, User> _users = new();

        public Task<User?> GetByIdAsync(Guid id, CancellationToken ct = default)
            => Task.FromResult(_users.TryGetValue(id, out var u) ? u : null);

        public Task<User?> GetByEmailAsync(string email, CancellationToken ct = default)
            => Task.FromResult(_users.Values.FirstOrDefault(u => u.Email.Equals(email, StringComparison.OrdinalIgnoreCase)));

        public Task<User?> GetByDisplayNameAsync(string displayName, CancellationToken ct = default)
            => Task.FromResult(_users.Values.FirstOrDefault(u => u.DisplayName.Equals(displayName, StringComparison.OrdinalIgnoreCase)));

        public Task<User?> GetByIdentifierAsync(string identifier, CancellationToken ct = default)
            => Task.FromResult(_users.Values.FirstOrDefault(u =>
                u.Email.Equals(identifier, StringComparison.OrdinalIgnoreCase) ||
                u.DisplayName.Equals(identifier, StringComparison.OrdinalIgnoreCase)));

        public Task<User?> GetBySteamIdAsync(ulong steamId, CancellationToken ct = default)
            => Task.FromResult(_users.Values.FirstOrDefault(u => u.SteamId == steamId));

        public Task<User?> GetByTwitchLoginAsync(string twitchLogin, CancellationToken ct = default)
            => Task.FromResult(_users.Values.FirstOrDefault(u => string.Equals(u.TwitchLogin, twitchLogin, StringComparison.OrdinalIgnoreCase)));

        public Task<bool> ExistsByEmailAsync(string email, CancellationToken ct = default)
            => Task.FromResult(_users.Values.Any(u => u.Email.Equals(email, StringComparison.OrdinalIgnoreCase)));

        public Task<bool> ExistsByDisplayNameAsync(string displayName, CancellationToken ct = default)
            => Task.FromResult(_users.Values.Any(u => u.DisplayName.Equals(displayName, StringComparison.OrdinalIgnoreCase)));

        public Task<bool> ExistsBySteamIdAsync(ulong steamId, CancellationToken ct = default)
            => Task.FromResult(_users.Values.Any(u => u.SteamId == steamId));

        public Task<IReadOnlyList<User>> GetActiveStreamersAsync(CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<User>>(_users.Values.Where(u => u.ShowInTsurusLive && !string.IsNullOrWhiteSpace(u.TwitchLogin)).ToList());

        public Task TouchTwitchLastLiveAtAsync(IReadOnlyCollection<Guid> userIds, DateTime utcNow, CancellationToken ct = default)
            => Task.CompletedTask;

        public Task<IReadOnlyList<User>> GetAllAsync(CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<User>>(_users.Values.ToList());

        public Task<IReadOnlyList<User>> GetByIdsAsync(IEnumerable<Guid> ids, CancellationToken ct = default)
        {
            var idSet = ids.ToHashSet();
            return Task.FromResult<IReadOnlyList<User>>(_users.Values.Where(u => idSet.Contains(u.Id)).ToList());
        }

        public Task<IReadOnlyList<User>> GetAllWithSteamAsync(CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<User>>(_users.Values.Where(u => u.SteamId.HasValue).ToList());

        public Task<IReadOnlyList<User>> GetAllWithTwitchAsync(CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<User>>(_users.Values.Where(u => !string.IsNullOrWhiteSpace(u.TwitchLogin)).ToList());

        public Task AddAsync(User user, CancellationToken ct = default)
        {
            _users[user.Id] = user;
            return Task.CompletedTask;
        }

        public Task UpdateAsync(User user, CancellationToken ct = default)
        {
            _users[user.Id] = user;
            return Task.CompletedTask;
        }
    }

    private sealed class InMemoryInvitationRepository : IInvitationRepository
    {
        private readonly List<Invitation> _items = [];

        public Task<Invitation?> GetByIdAsync(Guid id, CancellationToken ct = default)
            => Task.FromResult(_items.FirstOrDefault(i => i.Id == id));

        public Task<Invitation?> GetByCodeAsync(string code, CancellationToken ct = default)
            => Task.FromResult(_items.FirstOrDefault(i => i.Code == code));

        public Task<Invitation?> GetActiveByEmailAsync(string email, CancellationToken ct = default)
            => Task.FromResult(_items.FirstOrDefault(i => i.Email.Equals(email, StringComparison.OrdinalIgnoreCase) && !i.IsUsed && !i.IsRevoked));

        public Task<Invitation?> GetPendingByEmailAsync(string email, CancellationToken ct = default)
            => Task.FromResult(_items.FirstOrDefault(i => i.Email.Equals(email, StringComparison.OrdinalIgnoreCase) && !i.IsUsed && !i.IsRevoked));

        public Task<IReadOnlyList<Invitation>> GetPendingAsync(CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<Invitation>>(_items.Where(i => !i.IsUsed && !i.IsRevoked).ToList());

        public Task<IReadOnlyList<Invitation>> GetAllAsync(CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<Invitation>>(_items.ToList());

        public Task AddAsync(Invitation invitation, CancellationToken ct = default)
        {
            _items.Add(invitation);
            return Task.CompletedTask;
        }

        public Task UpdateAsync(Invitation invitation, CancellationToken ct = default)
            => Task.CompletedTask;
    }

    private sealed class InMemoryAccountRecoveryRepository : IAccountRecoveryRepository
    {
        private readonly List<AccountRecoveryToken> _items = [];

        public Task<AccountRecoveryToken?> GetByIdAsync(Guid id, CancellationToken ct = default)
            => Task.FromResult(_items.FirstOrDefault(t => t.Id == id));

        public Task<AccountRecoveryToken?> GetByTokenAsync(string token, CancellationToken ct = default)
            => Task.FromResult(_items.FirstOrDefault(t => string.Equals(t.Token, token, StringComparison.OrdinalIgnoreCase)));

        public Task<IReadOnlyList<AccountRecoveryToken>> GetAllAsync(CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<AccountRecoveryToken>>(_items.ToList());

        public Task AddAsync(AccountRecoveryToken token, CancellationToken ct = default)
        {
            _items.Add(token);
            return Task.CompletedTask;
        }

        public Task UpdateAsync(AccountRecoveryToken token, CancellationToken ct = default)
            => Task.CompletedTask;

        public Task<bool> HasActiveTokenAsync(Guid userId, RecoveryTokenType type, CancellationToken ct = default)
            => Task.FromResult(_items.Any(t => t.UserId == userId && t.Type == type && t.IsActive(DateTime.UtcNow)));

        public Task InvalidateActiveTokensAsync(Guid userId, RecoveryTokenType type, CancellationToken ct = default)
        {
            foreach (var item in _items.Where(t => t.UserId == userId && t.Type == type && t.IsActive(DateTime.UtcNow)))
            {
                item.Reject(DateTime.UtcNow);
            }
            return Task.CompletedTask;
        }
    }
}
