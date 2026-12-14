using System.Security.Claims;
using BuildingBlocks.Domain;
using Identity.Application.Common.Interfaces;
using Identity.Application.Features.Auth.AdminClearTwitchChannel;
using Identity.Application.Features.Auth.RegisterWithInvitation;
using Identity.Application.Features.Auth.ResetPassword;
using Identity.Application.Features.Invitations.CreateInvitation;
using Identity.Application.Features.Invitations.GetInvitations;
using Identity.Application.Features.Invitations.RevokeInvitation;
using Identity.Application.Features.Members.UpdateMemberStatus;
using Identity.Contracts.Auth;
using Identity.Domain.Entities;
using Identity.Domain.Enums;
using Identity.Domain.Repositories;
using Identity.Infrastructure.Persistence;
using Identity.Infrastructure.Repositories;
using Identity.Infrastructure.Security;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Connections.Features;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using TournamentCreator.WebApi.Controllers.v1;
using TournamentCreator.WebApi.Hubs.v1;
using TournamentCreator.WebApi.Services;
using Tournaments.Application.Common.Interfaces;
using Tournaments.Application.Common.Services;
using Tournaments.Application.Features.Draft.RenameTeam;
using Tournaments.Application.Features.Matches.RecordReplayResult;
using Tournaments.Application.Features.Tournaments.CreateTournament;
using Tournaments.Application.Features.Tournaments.DeleteTournament;
using Tournaments.Application.Features.Tournaments.GetTournamentById;
using Tournaments.Contracts.Replay;
using Tournaments.Contracts.Tournaments;
using Tournaments.Domain.Entities;
using Tournaments.Domain.Enums;
using Tournaments.Domain.ValueObjects;
using Tournaments.Infrastructure;
using Tournaments.Infrastructure.Persistence;
using Tournaments.Infrastructure.ReplayParsing;
using Tournaments.Infrastructure.Repositories;
using Xunit;

namespace Tournaments.UnitTests;

public class Wave1SecurityHardeningTests
{
    private const string RootEmail = "root@tournament.local";

    private static IRootOwnerService CreateRootOwnerService() =>
        new RootOwnerService(Options.Create(new RootOwnerOptions { Email = RootEmail }));

    #region 1. BFLA em Convites & AdminClearTwitchChannel

    [Fact]
    public async Task GetInvitationsHandler_ShouldFilterByCallerHierarchy()
    {
        var userRepo = new InMemoryUserRepository();
        var inviteRepo = new InMemoryInvitationRepository();
        var rootOwnerService = CreateRootOwnerService();

        var root = new User(RootEmail, "hash", "RootOwner", UserRole.SuperAdmin);
        var coSuper = new User("cosuper@dota.local", "hash", "CoSuper", UserRole.SuperAdmin);
        var tAdmin = new User("tadmin@dota.local", "hash", "TAdmin", UserRole.TournamentAdmin);
        var player = new User("player@dota.local", "hash", "Player", UserRole.User);
        await userRepo.AddAsync(root);
        await userRepo.AddAsync(coSuper);
        await userRepo.AddAsync(tAdmin);
        await userRepo.AddAsync(player);

        var userInvite = new Invitation("u@dota.local", UserRole.User, tAdmin.Id);
        var adminInvite = new Invitation("a@dota.local", UserRole.TournamentAdmin, coSuper.Id);
        var superInvite = new Invitation("s@dota.local", UserRole.SuperAdmin, root.Id);
        await inviteRepo.AddAsync(userInvite);
        await inviteRepo.AddAsync(adminInvite);
        await inviteRepo.AddAsync(superInvite);

        // TournamentAdmin vê apenas convites User
        var asTAdmin = await new GetInvitationsHandler(
            inviteRepo, new StubCurrentUser(tAdmin.Id, "TournamentAdmin"), userRepo, rootOwnerService)
            .Handle(new GetInvitationsQuery(), CancellationToken.None);
        Assert.Single(asTAdmin);
        Assert.Equal(userInvite.Id, asTAdmin[0].Id);

        // SuperAdmin comum vê User + TournamentAdmin (nunca SuperAdmin)
        var asCoSuper = await new GetInvitationsHandler(
            inviteRepo, new StubCurrentUser(coSuper.Id, "SuperAdmin"), userRepo, rootOwnerService)
            .Handle(new GetInvitationsQuery(), CancellationToken.None);
        Assert.Equal(2, asCoSuper.Count);
        Assert.DoesNotContain(asCoSuper, i => i.TargetRole == nameof(UserRole.SuperAdmin));

        // RootOwner vê todos os convites
        var asRoot = await new GetInvitationsHandler(
            inviteRepo, new StubCurrentUser(root.Id, "SuperAdmin"), userRepo, rootOwnerService)
            .Handle(new GetInvitationsQuery(), CancellationToken.None);
        Assert.Equal(3, asRoot.Count);

        // Usuário comum não vê nenhum convite
        var asUser = await new GetInvitationsHandler(
            inviteRepo, new StubCurrentUser(player.Id, "User"), userRepo, rootOwnerService)
            .Handle(new GetInvitationsQuery(), CancellationToken.None);
        Assert.Empty(asUser);
    }

    [Fact]
    public async Task CreateInvitationHandler_ShouldNotLeakExistingPendingInviteWithHigherOrDifferentRole()
    {
        var userRepo = new InMemoryUserRepository();
        var inviteRepo = new InMemoryInvitationRepository();
        var rootOwnerService = CreateRootOwnerService();

        var root = new User(RootEmail, "hash", "RootOwner", UserRole.SuperAdmin);
        var tAdmin = new User("tadmin@dota.local", "hash", "TAdmin", UserRole.TournamentAdmin);
        await userRepo.AddAsync(root);
        await userRepo.AddAsync(tAdmin);

        var superInvite = new Invitation("target@dota.local", UserRole.SuperAdmin, root.Id);
        await inviteRepo.AddAsync(superInvite);

        // TournamentAdmin tenta criar convite User para o mesmo e-mail -> NÃO pode vazar o código do convite SuperAdmin!
        var handler = new CreateInvitationHandler(
            inviteRepo, userRepo, new StubCurrentUser(tAdmin.Id, "TournamentAdmin"), rootOwnerService);
        var result = await handler.Handle(new CreateInvitationCommand("target@dota.local", UserRole.User, 24), CancellationToken.None);

        Assert.True(result.IsFailure);
        Assert.Contains("Já existe um convite pendente ativo", result.Error);
    }

    [Fact]
    public async Task RevokeInvitationHandler_ShouldEnforceRoleHierarchy()
    {
        var userRepo = new InMemoryUserRepository();
        var inviteRepo = new InMemoryInvitationRepository();
        var rootOwnerService = CreateRootOwnerService();

        var root = new User(RootEmail, "hash", "RootOwner", UserRole.SuperAdmin);
        var coSuper = new User("cosuper@dota.local", "hash", "CoSuper", UserRole.SuperAdmin);
        var tAdmin = new User("tadmin@dota.local", "hash", "TAdmin", UserRole.TournamentAdmin);
        await userRepo.AddAsync(root);
        await userRepo.AddAsync(coSuper);
        await userRepo.AddAsync(tAdmin);

        var adminInvite = new Invitation("ref@dota.local", UserRole.TournamentAdmin, coSuper.Id);
        var superInvite = new Invitation("super2@dota.local", UserRole.SuperAdmin, root.Id);
        await inviteRepo.AddAsync(adminInvite);
        await inviteRepo.AddAsync(superInvite);

        // TournamentAdmin não pode revogar convite de TournamentAdmin nem de SuperAdmin
        var tAdminRevoke = new RevokeInvitationHandler(
            inviteRepo, new StubCurrentUser(tAdmin.Id, "TournamentAdmin"), userRepo, rootOwnerService);
        Assert.True((await tAdminRevoke.Handle(new RevokeInvitationCommand(adminInvite.Id), CancellationToken.None)).IsFailure);
        Assert.True((await tAdminRevoke.Handle(new RevokeInvitationCommand(superInvite.Id), CancellationToken.None)).IsFailure);

        // Co-SuperAdmin não pode revogar convite de SuperAdmin, mas pode revogar TournamentAdmin
        var coSuperRevoke = new RevokeInvitationHandler(
            inviteRepo, new StubCurrentUser(coSuper.Id, "SuperAdmin"), userRepo, rootOwnerService);
        Assert.True((await coSuperRevoke.Handle(new RevokeInvitationCommand(superInvite.Id), CancellationToken.None)).IsFailure);
        Assert.True((await coSuperRevoke.Handle(new RevokeInvitationCommand(adminInvite.Id), CancellationToken.None)).IsSuccess);

        // RootOwner pode revogar convite de SuperAdmin
        var rootRevoke = new RevokeInvitationHandler(
            inviteRepo, new StubCurrentUser(root.Id, "SuperAdmin"), userRepo, rootOwnerService);
        Assert.True((await rootRevoke.Handle(new RevokeInvitationCommand(superInvite.Id), CancellationToken.None)).IsSuccess);
    }

    [Fact]
    public async Task AdminClearTwitchChannelHandler_ShouldEnforceAdminHierarchy()
    {
        var userRepo = new InMemoryUserRepository();
        var rootOwnerService = CreateRootOwnerService();

        var root = new User(RootEmail, "hash", "RootOwner", UserRole.SuperAdmin);
        var superAdmin = new User("super@dota.local", "hash", "SuperAdmin", UserRole.SuperAdmin);
        var tAdmin = new User("tadmin@dota.local", "hash", "TAdmin", UserRole.TournamentAdmin);
        var player = new User("player@dota.local", "hash", "Player", UserRole.User);

        root.UpdateTwitchChannel("root_tv");
        superAdmin.UpdateTwitchChannel("super_tv");
        player.UpdateTwitchChannel("player_tv");

        await userRepo.AddAsync(root);
        await userRepo.AddAsync(superAdmin);
        await userRepo.AddAsync(tAdmin);
        await userRepo.AddAsync(player);

        // TournamentAdmin não pode limpar canal de SuperAdmin nem de RootOwner
        var asTAdmin = new AdminClearTwitchChannelHandler(
            userRepo, new StubCurrentUser(tAdmin.Id, "TournamentAdmin"), rootOwnerService);
        Assert.True((await asTAdmin.Handle(new AdminClearTwitchChannelCommand(superAdmin.Id), CancellationToken.None)).IsFailure);
        Assert.True((await asTAdmin.Handle(new AdminClearTwitchChannelCommand(root.Id), CancellationToken.None)).IsFailure);
        Assert.True((await asTAdmin.Handle(new AdminClearTwitchChannelCommand(player.Id), CancellationToken.None)).IsSuccess);

        // SuperAdmin comum não pode limpar canal de RootOwner, mas pode de SuperAdmin comum
        var asCoSuper = new AdminClearTwitchChannelHandler(
            userRepo, new StubCurrentUser(superAdmin.Id, "SuperAdmin"), rootOwnerService);
        Assert.True((await asCoSuper.Handle(new AdminClearTwitchChannelCommand(root.Id), CancellationToken.None)).IsFailure);
        Assert.Equal("root_tv", (await userRepo.GetByIdAsync(root.Id))!.TwitchLogin);

        // RootOwner consegue limpar seu próprio canal
        var asRoot = new AdminClearTwitchChannelHandler(
            userRepo, new StubCurrentUser(root.Id, "SuperAdmin"), rootOwnerService);
        Assert.True((await asRoot.Handle(new AdminClearTwitchChannelCommand(root.Id), CancellationToken.None)).IsSuccess);
    }

    #endregion

    #region 2. Docker & Produção Security Validator

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Host=postgres;Port=5432;Database=Db;Username=postgres;Password=postgres")]
    [InlineData("Host=postgres;Port=5432;Database=Db;Username=postgres;Password=CHANGE_ME_IN_DEVELOPMENT_OR_ENV")]
    [InlineData("Host=postgres;Port=5432;Database=Db;Username=postgres")]
    [InlineData("not a valid === connection === string")]
    public void ProductionSecurityValidator_ValidateDatabaseConnectionString_InProduction_ShouldRejectWeakOrMissing(string? connStr)
    {
        Assert.Throws<InvalidOperationException>(() =>
            ProductionSecurityValidator.ValidateDatabaseConnectionString(connStr, isDevelopment: false));
    }

    [Fact]
    public void ProductionSecurityValidator_ValidateDatabaseConnectionString_ValidProdAndDev_ShouldPass()
    {
        ProductionSecurityValidator.ValidateDatabaseConnectionString(
            "Host=postgres;Port=5432;Database=TournamentEngineDb;Username=tc_app;Password=Str0ng#Prod!DbPass2026",
            isDevelopment: false);

        ProductionSecurityValidator.ValidateDatabaseConnectionString(null, isDevelopment: true);
    }

    [Fact]
    public void ProductionSecurityValidator_NormalizePostgresConnectionString_ShouldSupportNeonUriAndRejectWeakUri()
    {
        const string neonUri = "postgresql://neondb_owner:Str0ng%23Neon!Pass2026@ep-cool-rain-12345.us-east-2.aws.neon.tech/neondb?sslmode=require&channel_binding=require";

        var normalized = ProductionSecurityValidator.NormalizePostgresConnectionString(neonUri);
        Assert.NotNull(normalized);

        var npgsqlBuilder = new Npgsql.NpgsqlConnectionStringBuilder(normalized);
        Assert.Equal("ep-cool-rain-12345.us-east-2.aws.neon.tech", npgsqlBuilder.Host);
        Assert.Equal(5432, npgsqlBuilder.Port);
        Assert.Equal("neondb", npgsqlBuilder.Database);
        Assert.Equal("neondb_owner", npgsqlBuilder.Username);
        Assert.Equal("Str0ng#Neon!Pass2026", npgsqlBuilder.Password);
        Assert.Equal(Npgsql.SslMode.Require, npgsqlBuilder.SslMode);
        Assert.Equal(Npgsql.ChannelBinding.Require, npgsqlBuilder.ChannelBinding);

        ProductionSecurityValidator.ValidateDatabaseConnectionString(neonUri, isDevelopment: false);

        Assert.Throws<InvalidOperationException>(() =>
            ProductionSecurityValidator.ValidateDatabaseConnectionString(
                "postgresql://postgres:postgres@ep-cool-rain-12345.us-east-2.aws.neon.tech/neondb?sslmode=require",
                isDevelopment: false));
    }

    [Fact]
    public void TournamentsInfrastructure_InProductionWithoutConnectionString_ShouldThrow()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IHostEnvironment>(new StubHostEnvironment(Environments.Production));
        services.AddTournamentsInfrastructure(configuration: null);

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        Assert.Throws<InvalidOperationException>(() =>
            scope.ServiceProvider.GetRequiredService<TournamentDbContext>());
    }

    [Fact]
    public void DockerCompose_ShouldHardenPostgresAndAdminerForProduction()
    {
        var dir = new DirectoryInfo(Directory.GetCurrentDirectory());
        string? composePath = null;
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "docker-compose.yml");
            if (File.Exists(candidate))
            {
                composePath = candidate;
                break;
            }
            dir = dir.Parent;
        }

        Assert.NotNull(composePath);
        var content = File.ReadAllText(composePath!);

        Assert.Contains("POSTGRES_PASSWORD:?POSTGRES_PASSWORD is required", content);
        Assert.DoesNotContain(":5432\"", content);
        Assert.DoesNotContain("Password=${POSTGRES_PASSWORD:-postgres}", content);
        Assert.Contains("profiles: [\"dev\"]", content);
        Assert.Contains("127.0.0.1:${ADMINER_PORT:-8088}:8080", content);
    }

    #endregion

    #region 3. SignalR pwd_iat & Desconexão Ativa

    [Fact]
    public async Task TournamentDraftHub_ShouldAbortAndRejectStalePwdIatToken()
    {
        var user = new User("sig@dota.local", "hash", "SignalPlayer", UserRole.User);
        var issuedAt = DateTime.UtcNow;
        user.UpdatePassword("newHash", revokeExistingSessions: true); // PasswordChangedAtUtc >= issuedAt

        var userRepo = new InMemoryUserRepository();
        await userRepo.AddAsync(user);

        var services = new ServiceCollection();
        services.AddMemoryCache();
        services.AddSingleton<IUserAuthStateCache, MemoryUserAuthStateCache>();
        services.AddScoped<IUserRepository>(_ => userRepo);
        var provider = services.BuildServiceProvider();

        var httpContext = new DefaultHttpContext { RequestServices = provider };
        httpContext.Features.Set<IHttpContextFeature>(new StubHttpContextFeature { HttpContext = httpContext });

        var stalePrincipal = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new Claim(ClaimTypes.Role, "User"),
            new Claim("pwd_iat", issuedAt.AddMinutes(-5).Ticks.ToString())
        ], "TestAuth"));

        var callerContext = new TrackingHubCallerContext(stalePrincipal, httpContext);
        var registry = new SignalRUserConnectionRegistry();
        var hub = new TournamentDraftHub(NullLogger<TournamentDraftHub>.Instance, registry)
        {
            Context = callerContext,
            Groups = new NoOpGroupManager()
        };

        var ex = await Assert.ThrowsAsync<HubException>(() => hub.JoinTournamentDraft(Guid.NewGuid()));
        Assert.Contains("alteração de senha", ex.Message);
        Assert.True(callerContext.WasAborted);
    }

    [Fact]
    public async Task ResetPasswordAndDeactivateMember_ShouldDisconnectActiveSignalRConnections()
    {
        var userRepo = new InMemoryUserRepository();
        var recoveryRepo = new InMemoryAccountRecoveryRepository();
        var hasher = new Pbkdf2PasswordHasher();

        var admin = new User("admin@dota.local", "hash", "Admin", UserRole.SuperAdmin);
        var target = new User("target@dota.local", "hash", "Target", UserRole.User);
        await userRepo.AddAsync(admin);
        await userRepo.AddAsync(target);

        var registry = new SignalRUserConnectionRegistry();
        var conn1 = new TrackingHubCallerContext(new ClaimsPrincipal(), new DefaultHttpContext());
        var conn2 = new TrackingHubCallerContext(new ClaimsPrincipal(), new DefaultHttpContext());
        registry.Register(target.Id, conn1);
        registry.Register(target.Id, conn2);

        var notifier = new TrackingUserRealtimeNotifier(registry);

        var token = new AccountRecoveryToken(target.Id, target.Email, RecoveryTokenType.PasswordReset, TimeSpan.FromHours(1));
        await recoveryRepo.AddAsync(token);

        var resetHandler = new ResetPasswordHandler(
            userRepo, recoveryRepo, hasher, userRealtimeNotifier: notifier);
        var resetRes = await resetHandler.Handle(
            new ResetPasswordCommand(token.Token, "NewStrongPass!1", "NewStrongPass!1"),
            CancellationToken.None);

        Assert.True(resetRes.IsSuccess);
        Assert.True(conn1.WasAborted);
        Assert.True(conn2.WasAborted);

        // Registra nova conexão e desativa usuário -> deve desconectar novamente
        var conn3 = new TrackingHubCallerContext(new ClaimsPrincipal(), new DefaultHttpContext());
        registry.Register(target.Id, conn3);

        var statusHandler = new UpdateMemberStatusHandler(
            userRepo, new StubCurrentUser(admin.Id, "SuperAdmin"), userRealtimeNotifier: notifier);
        var banRes = await statusHandler.Handle(new UpdateMemberStatusCommand(target.Id, false, "Banido"), CancellationToken.None);

        Assert.True(banRes.IsSuccess);
        Assert.True(conn3.WasAborted);
    }

    #endregion

    #region 4. DoS em SSE & Validação de Torneio

    [Fact]
    public async Task TournamentWebhookStreamService_ShouldEnforcePerUserAndGlobalLimits_With429()
    {
        var streamService = new TournamentWebhookStreamService(maxConnectionsPerUser: 2, maxGlobalConnections: 3);

        // Usuário A abre 2 conexões (permitido); 3ª do Usuário A deve ser rejeitada
        Assert.True(streamService.TrySubscribe(null, "user-a", out var subA1, out _, out _));
        Assert.True(streamService.TrySubscribe(null, "user-a", out var subA2, out _, out _));
        Assert.False(streamService.TrySubscribe(null, "user-a", out _, out _, out var userLimitReason));
        Assert.NotNull(userLimitReason);

        // Usuário B abre a 3ª conexão global; 4ª conexão global (Usuário C) deve falhar via StreamToResponseAsync com HTTP 429
        Assert.True(streamService.TrySubscribe(null, "user-b", out var subB1, out _, out _));

        var httpCtx = new DefaultHttpContext();
        httpCtx.Response.Body = new MemoryStream();
        await streamService.StreamToResponseAsync(httpCtx.Response, null, CancellationToken.None, "user-c");

        Assert.Equal(StatusCodes.Status429TooManyRequests, httpCtx.Response.StatusCode);
        Assert.Equal("application/problem+json", httpCtx.Response.ContentType);

        // Ao dar Unsubscribe, libera os slots
        streamService.Unsubscribe(null, subA1);
        Assert.True(streamService.TrySubscribe(null, "user-a", out var subA3, out _, out _));
        streamService.Unsubscribe(null, subA2);
        streamService.Unsubscribe(null, subA3);
        streamService.Unsubscribe(null, subB1);
        Assert.Equal(0, streamService.ActiveGlobalConnections);
    }

    [Fact]
    public async Task TournamentsController_StreamEvents_WhenTournamentDoesNotExist_ShouldReturn404()
    {
        var controller = new TournamentsController(
            new NullTournamentSender(),
            new NoOpStorage(),
            new TournamentWebhookStreamService(),
            new BannerImageValidator());

        var result = await controller.StreamEvents(Guid.NewGuid(), CancellationToken.None);

        var notFound = Assert.IsType<NotFoundObjectResult>(result);
        Assert.Equal(StatusCodes.Status404NotFound, notFound.StatusCode);
    }

    #endregion

    #region 5. Unit of Work Multi-Agregado

    [Fact]
    public async Task MultiAggregateHandlers_ShouldExecuteWritesInsideUnitOfWorkTransaction()
    {
        var uow = new SpyUnitOfWork();
        var tourneyRepo = new InMemoryTournamentRepository();
        var draftRepo = new InMemoryDraftSessionRepository();
        var matchRepo = new InMemoryMatchSeriesRepository();

        // 1. DeleteTournamentHandler
        var cleanTourney = new Tournament(
            "UoW Cup",
            TournamentFormatConfig.Create(TournamentType.DirectPlayoffs, PlayoffFormat.SingleElimination, 4).Value!,
            SeriesConfig.Create(SeriesFormat.Bo1, SeriesFormat.Bo3, SeriesFormat.Bo3).Value!);
        await tourneyRepo.AddAsync(cleanTourney);
        var deleteHandler = new DeleteTournamentHandler(tourneyRepo, matchRepo, draftRepo, unitOfWork: uow);
        await deleteHandler.Handle(new DeleteTournamentCommand(cleanTourney.Id), CancellationToken.None);
        Assert.Equal(1, uow.TransactionCalls);

        // 2. RenameTeamHandler
        var renameTourney = new Tournament(
            "Rename Cup",
            TournamentFormatConfig.Create(TournamentType.DirectPlayoffs, PlayoffFormat.SingleElimination, 4).Value!,
            SeriesConfig.Create(SeriesFormat.Bo1, SeriesFormat.Bo3, SeriesFormat.Bo3).Value!);
        await tourneyRepo.AddAsync(renameTourney);
        var draft = new DraftSession(renameTourney.Id, 4);
        await draftRepo.AddAsync(draft);
        var renameHandler = new RenameTeamHandler(draftRepo, tourneyRepo, new NoOpNotifier(), matchRepo, unitOfWork: uow);
        await renameHandler.Handle(
            new RenameTeamCommand(draft.Id, draft.Teams.First().Id, "New Team Name", draft.DraftVersion, "admin", IsAdmin: true),
            CancellationToken.None);
        Assert.Equal(2, uow.TransactionCalls);

        // 3. RecordReplayResultHandler + BracketProgressionService
        var progression = new BracketProgressionService(tourneyRepo, matchRepo, new NoOpNotifier(), uow);
        var t1 = Guid.NewGuid();
        var t2 = Guid.NewGuid();
        var series = new MatchSeries(renameTourney.Id, "SF1", SeriesFormat.Bo1, 1);
        series.AssignTeams(t1, "Team 1", t2, "Team 2");
        await matchRepo.AddAsync(series);
        var replayHandler = new RecordReplayResultHandler(matchRepo, tourneyRepo, progression, unitOfWork: uow);
        var dto = new MatchResultIngestionDto(series.Id, 1, t1, 1800, 25, 10, 99887766, PlayerStats: null);
        await replayHandler.Handle(new RecordReplayResultCommand(dto), CancellationToken.None);
        Assert.Equal(4, uow.TransactionCalls); // 1 do RecordReplayResultHandler + 1 do ProgressBracketAsync
    }

    #endregion

    #region 6. AccountRecovery ValueConverter, Replay stdErr Sanitization & Min Password 8

    [Fact]
    public void EfAccountRecoveryRepository_WhenJwtSecretMissing_ShouldThrow()
    {
        var dbOptions = new DbContextOptionsBuilder<IdentityDbContext>()
            .UseNpgsql("Host=localhost;Database=Test")
            .Options;
        using var ctx = new IdentityDbContext(dbOptions);

        Assert.Throws<InvalidOperationException>(() =>
            new EfAccountRecoveryRepository(ctx, Options.Create(new JwtOptions { SecretKey = "" })));
    }

    [Fact]
    public void IdentityDbContext_WithJwtSecret_ShouldConfigureTokenValueConverter()
    {
        var dbOptions = new DbContextOptionsBuilder<IdentityDbContext>()
            .UseNpgsql("Host=localhost;Database=Test")
            .Options;
        var jwtOpts = Options.Create(new JwtOptions { SecretKey = "SuperSecretJwtKeyForUnitTesting32Chars!" });
        using var ctx = new IdentityDbContext(dbOptions, jwtOpts);

        var entityType = ctx.Model.FindEntityType(typeof(AccountRecoveryToken));
        Assert.NotNull(entityType);

        var tokenProp = entityType!.FindProperty(nameof(AccountRecoveryToken.Token));
        Assert.NotNull(tokenProp);

        var converter = tokenProp!.GetValueConverter();
        Assert.NotNull(converter);

        const string plain = "abcdef1234567890abcdef1234567890";
        var cipher = converter!.ConvertToProvider(plain) as string;
        Assert.NotNull(cipher);
        Assert.StartsWith("v1:", cipher);
        Assert.DoesNotContain(plain, cipher);

        var roundTrip = converter.ConvertFromProvider(cipher) as string;
        Assert.Equal(plain, roundTrip);
    }

    [Fact]
    public async Task PasswordHandlers_ShouldEnforceMinimumLengthOf8()
    {
        var userRepo = new InMemoryUserRepository();
        var inviteRepo = new InMemoryInvitationRepository();
        var recoveryRepo = new InMemoryAccountRecoveryRepository();
        var hasher = new Pbkdf2PasswordHasher();

        var invite = new Invitation("p@dota.local", UserRole.User, Guid.NewGuid());
        await inviteRepo.AddAsync(invite);

        var regHandler = new RegisterWithInvitationHandler(
            inviteRepo, userRepo, hasher, new StubJwtGen(), new StubOpenDota());
        var regResult = await regHandler.Handle(
            new RegisterWithInvitationCommand(invite.Code, "Short7!", "Player7", "p@dota.local", 76561198012345678ul),
            CancellationToken.None);
        Assert.True(regResult.IsFailure);
        Assert.Contains("8 caracteres", regResult.Error);

        var resetHandler = new ResetPasswordHandler(userRepo, recoveryRepo, hasher);
        var resetResult = await resetHandler.Handle(
            new ResetPasswordCommand("any-token", "Short7!", "Short7!"),
            CancellationToken.None);
        Assert.True(resetResult.IsFailure);
        Assert.Contains("8 caracteres", resetResult.Error);
    }

    [Fact]
    public async Task GoCliReplayParserService_WhenProcessFails_ShouldSanitizeStdErrFromDomainException()
    {
        if (!OperatingSystem.IsWindows())
            return;

        var tempDir = Path.Combine(Path.GetTempPath(), "tc_stderr_test_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        var cmdPath = Path.Combine(tempDir, "parsegodota.cmd");
        await File.WriteAllTextAsync(cmdPath, "@echo off\r\necho SECRET_INTERNAL_STACK_TRACE_LEAK 1>&2\r\nexit /b 1\r\n");

        try
        {
            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ReplayParser:ExecutablePath"] = cmdPath
                })
                .Build();

            var parser = new GoCliReplayParserService(config, NullLogger<GoCliReplayParserService>.Instance);
            var buffer = new byte[520 * 1024];
            System.Text.Encoding.ASCII.GetBytes("PBDEMS2\0").CopyTo(buffer, 0);
            using var stream = new MemoryStream(buffer);

            var ex = await Assert.ThrowsAsync<DomainException>(() =>
                parser.ParseReplayAsync(stream, "test.dem", CancellationToken.None));

            Assert.DoesNotContain("SECRET_INTERNAL_STACK_TRACE_LEAK", ex.Message);
            Assert.Contains("Não foi possível analisar o arquivo de replay", ex.Message);
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { /* ignore */ }
        }
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData("/uploads/banners/abc123.png", true)]
    [InlineData("/banners/abc123.png", false)]
    [InlineData("https://evil.com/banner.png", false)]
    [InlineData("/uploads/banners/../secret.png", false)]
    [InlineData("/uploads/banners/sub/file.png", false)]
    [InlineData("/uploads/banners/file.png?x=1", false)]
    [InlineData("/uploads/banners/file.png#frag", false)]
    public void CreateTournamentValidator_BannerUrl_ShouldAllowOnlyLocalUploadsBanners(string? url, bool expected)
    {
        var validator = new CreateTournamentValidator();
        var cmd = new CreateTournamentCommand(
            "Copa Tsurus 2026",
            TournamentType.GroupStageAndPlayoffs,
            PlayoffFormat.SingleElimination,
            4,
            1,
            SeriesFormat.Bo1,
            SeriesFormat.Bo3,
            SeriesFormat.Bo5,
            BannerUrl: url,
            StartDateUtc: DateTime.UtcNow);

        Assert.Equal(expected, validator.Validate(cmd).IsValid);
    }

    #endregion

    #region Stubs

    private sealed class StubCurrentUser(Guid userId, string role) : ICurrentUserService
    {
        public Guid? UserId => userId;
        public string? Email => $"{role.ToLowerInvariant()}@dota.local";
        public string? Role => role;
        public bool IsAuthenticated => true;
        public bool IsSuperAdmin => string.Equals(role, "SuperAdmin", StringComparison.OrdinalIgnoreCase);
        public bool IsTournamentAdmin => IsSuperAdmin || string.Equals(role, "TournamentAdmin", StringComparison.OrdinalIgnoreCase);
    }

    private sealed class StubHostEnvironment(string environmentName) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = environmentName;
        public string ApplicationName { get; set; } = "Test";
        public string ContentRootPath { get; set; } = Directory.GetCurrentDirectory();
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } = null!;
    }

    private sealed class StubHttpContextFeature : IHttpContextFeature
    {
        public HttpContext? HttpContext { get; set; }
    }

    private sealed class NoOpGroupManager : IGroupManager
    {
        public Task AddToGroupAsync(string connectionId, string groupName, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task RemoveFromGroupAsync(string connectionId, string groupName, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class TrackingHubCallerContext(ClaimsPrincipal user, HttpContext httpContext) : HubCallerContext
    {
        public bool WasAborted { get; private set; }
        public override string ConnectionId { get; } = Guid.NewGuid().ToString("N");
        public override string? UserIdentifier => user.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        public override ClaimsPrincipal? User => user;
        public override IDictionary<object, object?> Items { get; } = new Dictionary<object, object?>();
        public override IFeatureCollection Features => httpContext.Features;
        public override CancellationToken ConnectionAborted => CancellationToken.None;
        public override void Abort() => WasAborted = true;
    }

    private sealed class TrackingUserRealtimeNotifier(SignalRUserConnectionRegistry registry) : IUserRealtimeNotifier
    {
        public Task NotifySteamUnlockedAsync(Guid userId, SteamUnlockedEventDto evt, CancellationToken ct = default) => Task.CompletedTask;
        public Task DisconnectUserAsync(Guid userId, CancellationToken ct = default)
        {
            registry.AbortUserConnections(userId);
            return Task.CompletedTask;
        }
    }

    private sealed class NullTournamentSender : ISender
    {
        public Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellationToken = default)
        {
            if (request is GetTournamentByIdQuery)
                return Task.FromResult((TResponse)(object)null!);
            throw new NotSupportedException();
        }
        public Task Send<TRequest>(TRequest request, CancellationToken cancellationToken = default) where TRequest : IRequest => throw new NotSupportedException();
        public Task<object?> Send(object request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public IAsyncEnumerable<TResponse> CreateStream<TResponse>(IStreamRequest<TResponse> request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public IAsyncEnumerable<object?> CreateStream(object request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    private sealed class NoOpStorage : IFileStorageService
    {
        public Task<string> UploadAsync(Stream stream, string originalFileName, string contentType, CancellationToken cancellationToken = default) => Task.FromResult("/uploads/banners/x.png");
        public Task DeleteAsync(string fileUrl, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class NoOpNotifier : ITournamentRealtimeNotifier
    {
        public Task NotifyDraftStateSnapshotAsync(Guid tournamentId, Tournaments.Contracts.Draft.DraftStateSnapshotDto snapshot, CancellationToken ct = default) => Task.CompletedTask;
        public Task NotifySubstitutionStartedAsync(Guid tournamentId, Tournaments.Contracts.Draft.SubstitutionStartedEventDto evt, CancellationToken ct = default) => Task.CompletedTask;
        public Task NotifySubstitutionCanceledAsync(Guid tournamentId, Tournaments.Contracts.Draft.SubstitutionCanceledEventDto evt, CancellationToken ct = default) => Task.CompletedTask;
        public Task NotifyDraftCompletedAsync(Guid tournamentId, Tournaments.Contracts.Draft.DraftCompletedEventDto evt, CancellationToken ct = default) => Task.CompletedTask;
        public Task NotifyTournamentWebhookAsync(TournamentWebhookEventDto evt, CancellationToken ct = default) => Task.CompletedTask;
        public Task NotifySecuritySettingsChangedAsync(Tournaments.Contracts.Security.PublicSecurityStatusDto settings, CancellationToken ct = default) => Task.CompletedTask;
    }

    private sealed class SpyUnitOfWork : IUnitOfWork
    {
        public int TransactionCalls { get; private set; }
        public async Task ExecuteInTransactionAsync(Func<CancellationToken, Task> operation, CancellationToken cancellationToken = default)
        {
            TransactionCalls++;
            await operation(cancellationToken);
        }
    }

    private sealed class StubJwtGen : IJwtTokenGenerator
    {
        public (string Token, DateTime ExpiresAtUtc) GenerateToken(User user) => ("jwt-token", DateTime.UtcNow.AddHours(1));
    }

    private sealed class StubOpenDota : IOpenDotaProfileService
    {
        public Task<Identity.Contracts.Steam.DotaProfileLookupResult?> FetchProfileAsync(ulong steamId, CancellationToken ct = default) =>
            Task.FromResult<Identity.Contracts.Steam.DotaProfileLookupResult?>(null);
        public Task<ulong> ResolveSteamIdAsync(string identifierOrUrl, CancellationToken ct = default) => Task.FromResult(0ul);
    }

    #endregion
}
