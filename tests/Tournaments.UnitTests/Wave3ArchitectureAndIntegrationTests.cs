using System.Net;
using System.Net.Http.Headers;
using Asp.Versioning;
using Identity.Application;
using Identity.Application.Common.Interfaces;
using Identity.Domain.Entities;
using Identity.Domain.Enums;
using Identity.Domain.Repositories;
using Identity.Infrastructure;
using Identity.Infrastructure.Persistence;
using Identity.Infrastructure.Repositories;
using Identity.Infrastructure.Security;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using TournamentCreator.WebApi.Controllers.v1;
using TournamentCreator.WebApi.Middlewares;
using TournamentCreator.WebApi.Services;
using Tournaments.Application;
using Tournaments.Application.Common.Interfaces;
using Tournaments.Contracts.Draft;
using Tournaments.Contracts.Tournaments;
using Tournaments.Domain.Repositories;
using Tournaments.Infrastructure.Persistence;
using Tournaments.Infrastructure.Repositories;
using Xunit;

namespace Tournaments.UnitTests;

public class Wave3ArchitectureAndIntegrationTests
{
    [Fact]
    public void EfCoreContexts_ShouldHaveFormalMigrations_AndNoPendingModelChanges()
    {
        var identityOptions = new DbContextOptionsBuilder<IdentityDbContext>()
            .UseNpgsql(
                "Host=localhost;Database=MigrationCheck;Username=postgres;Password=postgres",
                npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory_Identity"))
            .Options;
        var jwtOpts = Options.Create(new JwtOptions { SecretKey = "SuperSecretKeyForMigrationVerification32!" });
        using var identityCtx = new IdentityDbContext(identityOptions, jwtOpts);

        var identityMigrations = identityCtx.Database.GetMigrations().ToList();
        Assert.True(identityMigrations.Count >= 2);
        Assert.Contains(identityMigrations, m => m.EndsWith("ReconcileLegacyIdentitySchema", StringComparison.Ordinal));
        Assert.False(identityCtx.Database.HasPendingModelChanges());

        var tournamentOptions = new DbContextOptionsBuilder<TournamentDbContext>()
            .UseNpgsql(
                "Host=localhost;Database=MigrationCheck;Username=postgres;Password=postgres",
                npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory_Tournaments"))
            .Options;
        using var tournamentCtx = new TournamentDbContext(tournamentOptions);

        var tournamentMigrations = tournamentCtx.Database.GetMigrations().ToList();
        Assert.True(tournamentMigrations.Count >= 2);
        Assert.Contains(tournamentMigrations, m => m.EndsWith("ReconcileLegacyTournamentsSchema", StringComparison.Ordinal));
        Assert.False(tournamentCtx.Database.HasPendingModelChanges());
    }

    [Fact]
    public void ProductionInfrastructureAssemblies_ShouldNotContainInMemoryRepositories()
    {
        var identityTypes = typeof(IdentityDbContext).Assembly.GetTypes();
        var tournamentTypes = typeof(TournamentDbContext).Assembly.GetTypes();

        Assert.DoesNotContain(identityTypes, t => t.Name.StartsWith("InMemory", StringComparison.Ordinal));
        Assert.DoesNotContain(tournamentTypes, t => t.Name.StartsWith("InMemory", StringComparison.Ordinal));
    }

    [Fact]
    public async Task KestrelIntegration_ForwardedHeaders_Sse404_AndSse429_ShouldWorkEndToEnd()
    {
        var userRepo = new InMemoryUserRepository();
        var inviteRepo = new InMemoryInvitationRepository();
        var recoveryRepo = new InMemoryAccountRecoveryRepository();
        var draftRepo = new InMemoryDraftSessionRepository();
        var tourneyRepo = new InMemoryTournamentRepository();
        var matchRepo = new InMemoryMatchSeriesRepository();
        var securityRepo = new InMemorySystemSecuritySettingsRepository();

        var user = new User("sseuser@dota.local", "hash", "SseUser", UserRole.User);
        await userRepo.AddAsync(user);

        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = Environments.Development
        });

        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Jwt:SecretKey"] = "TestSuiteSuperSecureJwtSigningKeyMinimum32Bytes!",
            ["Jwt:Issuer"] = "TournamentCreator",
            ["Jwt:Audience"] = "TournamentCreatorApp",
            ["Jwt:ExpiryMinutes"] = "60"
        });

        builder.Services.AddProblemDetails();
        builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
        builder.Services.AddApiVersioning(options =>
        {
            options.DefaultApiVersion = new ApiVersion(1, 0);
            options.AssumeDefaultVersionWhenUnspecified = true;
            options.ApiVersionReader = new UrlSegmentApiVersionReader();
        });
        builder.Services.AddControllers()
            .AddApplicationPart(typeof(TournamentsController).Assembly);

        builder.Services.AddTournamentsApplication();
        builder.Services.AddIdentityApplication();
        builder.Services.AddIdentityInfrastructure(builder.Configuration);

        builder.Services.AddScoped<IUserRepository>(_ => userRepo);
        builder.Services.AddScoped<IInvitationRepository>(_ => inviteRepo);
        builder.Services.AddScoped<IAccountRecoveryRepository>(_ => recoveryRepo);
        builder.Services.AddScoped<IDraftSessionRepository>(_ => draftRepo);
        builder.Services.AddScoped<ITournamentRepository>(_ => tourneyRepo);
        builder.Services.AddScoped<IMatchSeriesRepository>(_ => matchRepo);
        builder.Services.AddScoped<IPendingReplaySubmissionRepository>(_ => new InMemoryPendingReplaySubmissionRepository());
        builder.Services.AddScoped<ISystemSecuritySettingsRepository>(_ => securityRepo);
        builder.Services.AddScoped<ITournamentPlayerAwardRepository>(_ => new InMemoryTournamentPlayerAwardRepository());
        builder.Services.AddSingleton(_ => new TournamentWebhookStreamService(maxConnectionsPerUser: 2, maxGlobalConnections: 10));
        builder.Services.AddSingleton<IBannerImageValidator, BannerImageValidator>();
        builder.Services.AddScoped<IFileStorageService, NoOpStorageService>();
        builder.Services.AddScoped<IProMatchesService, NoOpProMatchesService>();
        builder.Services.AddScoped<IDotaReplayParserService, NoOpReplayParserService>();
        builder.Services.AddScoped<ITournamentRealtimeNotifier, NoOpNotifier>();

        await using var app = builder.Build();
        app.Urls.Add("http://127.0.0.1:0");

        var forwardedOptions = new ForwardedHeadersOptions
        {
            ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto,
            ForwardLimit = 2
        };
        forwardedOptions.KnownIPNetworks.Clear();
        forwardedOptions.KnownProxies.Clear();
        forwardedOptions.KnownIPNetworks.Add(System.Net.IPNetwork.Parse("127.0.0.0/8"));
        app.UseForwardedHeaders(forwardedOptions);

        app.UseExceptionHandler();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapControllers();
        app.MapGet("/test-scheme", (HttpContext ctx) => Results.Ok(ctx.Request.Scheme)).AllowAnonymous();

        await app.StartAsync();

        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        var tokenGen = app.Services.GetRequiredService<IJwtTokenGenerator>();
        var (jwt, _) = tokenGen.GenerateToken(user);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", jwt);

        // 1. UseForwardedHeaders aplica X-Forwarded-Proto de loopback
        using var schemeReq = new HttpRequestMessage(HttpMethod.Get, "/test-scheme");
        schemeReq.Headers.Add("X-Forwarded-Proto", "https");
        var schemeResp = await client.SendAsync(schemeReq);
        Assert.Equal(HttpStatusCode.OK, schemeResp.StatusCode);
        Assert.Equal("\"https\"", await schemeResp.Content.ReadAsStringAsync());

        // 2. SSE de torneio inexistente retorna 404 antes de abrir stream
        var notFoundResp = await client.GetAsync($"/api/v1/tournaments/{Guid.NewGuid()}/events");
        Assert.Equal(HttpStatusCode.NotFound, notFoundResp.StatusCode);

        // 3. Limite por usuário em SSE retorna 429 na 3ª conexão simultânea
        using var cts = new CancellationTokenSource();
        using var sseResp1 = await client.GetAsync("/api/v1/tournaments/events", HttpCompletionOption.ResponseHeadersRead, cts.Token);
        using var sseResp2 = await client.GetAsync("/api/v1/tournaments/events", HttpCompletionOption.ResponseHeadersRead, cts.Token);
        Assert.Equal(HttpStatusCode.OK, sseResp1.StatusCode);
        Assert.Equal(HttpStatusCode.OK, sseResp2.StatusCode);

        using var sseResp3 = await client.GetAsync("/api/v1/tournaments/events");
        Assert.Equal(HttpStatusCode.TooManyRequests, sseResp3.StatusCode);

        await cts.CancelAsync();
    }

    [Fact]
    public async Task LivePostgres_OptionalMigrationUnitOfWorkAndRecoveryRoundTrip_ShouldPassWhenConfigured()
    {
        var connStr = Environment.GetEnvironmentVariable("TEST_POSTGRES_CONNECTION");
        if (string.IsNullOrWhiteSpace(connStr))
        {
            return;
        }

        var jwtOpts = Options.Create(new JwtOptions { SecretKey = "LivePostgresIntegrationTestSecretKey32!" });
        var identityOpts = new DbContextOptionsBuilder<IdentityDbContext>()
            .UseNpgsql(connStr, npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory_Identity"))
            .Options;
        var tournamentOpts = new DbContextOptionsBuilder<TournamentDbContext>()
            .UseNpgsql(connStr, npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory_Tournaments"))
            .Options;

        await using var identityCtx = new IdentityDbContext(identityOpts, jwtOpts);
        await using var tournamentCtx = new TournamentDbContext(tournamentOpts);

        await tournamentCtx.Database.MigrateAsync();
        await identityCtx.Database.MigrateAsync();

        var recoveryRepo = new EfAccountRecoveryRepository(identityCtx, jwtOpts);
        var token = new AccountRecoveryToken(Guid.NewGuid(), "livepg@dota.local", RecoveryTokenType.PasswordReset, TimeSpan.FromMinutes(30));
        await recoveryRepo.AddAsync(token);

        var loaded = await recoveryRepo.GetByTokenAsync(token.Token);
        Assert.NotNull(loaded);
        Assert.Equal(token.Token, loaded!.Token);
    }

    private sealed class NoOpStorageService : IFileStorageService
    {
        public Task<string> UploadAsync(Stream stream, string originalFileName, string contentType, CancellationToken cancellationToken = default) => Task.FromResult("/uploads/banners/test.png");
        public Task DeleteAsync(string fileUrl, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class NoOpProMatchesService : IProMatchesService
    {
        public Task<Tournaments.Contracts.ProMatches.ProMatchesOverviewDto> GetOverviewAsync(CancellationToken ct = default) => throw new NotImplementedException();
    }

    private sealed class NoOpReplayParserService : IDotaReplayParserService
    {
        public Task<Tournaments.Contracts.Replay.ParseGoDotaOutputDto> ParseReplayAsync(Stream replayStream, string originalFileName, CancellationToken cancellationToken = default) => throw new NotImplementedException();
    }

    private sealed class NoOpNotifier : ITournamentRealtimeNotifier
    {
        public Task NotifyDraftStateSnapshotAsync(Guid tournamentId, DraftStateSnapshotDto snapshot, CancellationToken ct = default) => Task.CompletedTask;
        public Task NotifySubstitutionStartedAsync(Guid tournamentId, SubstitutionStartedEventDto evt, CancellationToken ct = default) => Task.CompletedTask;
        public Task NotifySubstitutionCanceledAsync(Guid tournamentId, SubstitutionCanceledEventDto evt, CancellationToken ct = default) => Task.CompletedTask;
        public Task NotifyDraftCompletedAsync(Guid tournamentId, DraftCompletedEventDto evt, CancellationToken ct = default) => Task.CompletedTask;
        public Task NotifyTournamentWebhookAsync(TournamentWebhookEventDto evt, CancellationToken ct = default) => Task.CompletedTask;
        public Task NotifySecuritySettingsChangedAsync(Tournaments.Contracts.Security.PublicSecurityStatusDto settings, CancellationToken ct = default) => Task.CompletedTask;
    }
}
