using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Asp.Versioning;
using BuildingBlocks.Domain;
using Identity.Application;
using Identity.Application.Common.Interfaces;
using Identity.Application.Features.Invitations.ValidateInvitation;
using Identity.Application.Features.Members;
using Identity.Domain.Entities;
using Identity.Domain.Enums;
using Identity.Domain.Repositories;
using Identity.Infrastructure;
using Identity.Infrastructure.Repositories;
using Identity.Infrastructure.Security;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using TournamentCreator.WebApi.Controllers.v1.Requests;
using TournamentCreator.WebApi.Hubs.v1;
using TournamentCreator.WebApi.Middlewares;
using TournamentCreator.WebApi.Services;
using Tournaments.Application;
using Tournaments.Application.Common.Interfaces;
using Tournaments.Application.Features.Matches.UploadMatchReplay;
using Tournaments.Contracts.Draft;
using Tournaments.Contracts.Tournaments;
using Tournaments.Domain.Entities;
using Tournaments.Domain.Enums;
using Tournaments.Domain.Repositories;
using Tournaments.Domain.ValueObjects;
using Tournaments.Infrastructure.Repositories;
using Xunit;

namespace Tournaments.UnitTests;

public class AppSecAuditVerificationTests
{
    private sealed class NoOpFileStorageService : IFileStorageService
    {
        public Task<string> UploadAsync(Stream stream, string originalFileName, string contentType, CancellationToken cancellationToken = default)
            => Task.FromResult("/uploads/banners/test.png");
        public Task DeleteAsync(string fileUrl, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class NoOpProMatchesService : IProMatchesService
    {
        public Task<Tournaments.Contracts.ProMatches.ProMatchesOverviewDto> GetOverviewAsync(CancellationToken ct = default)
            => throw new NotImplementedException();
    }

    private sealed class NoOpDotaReplayParserService : IDotaReplayParserService
    {
        public Task<Tournaments.Contracts.Replay.ParseGoDotaOutputDto> ParseReplayAsync(Stream replayStream, string originalFileName, CancellationToken cancellationToken = default)
            => throw new NotImplementedException();
    }

    private sealed class NoOpTournamentRealtimeNotifier : ITournamentRealtimeNotifier
    {
        public Task NotifyDraftStateSnapshotAsync(Guid tournamentId, DraftStateSnapshotDto snapshot, CancellationToken ct = default) => Task.CompletedTask;
        public Task NotifySubstitutionStartedAsync(Guid tournamentId, SubstitutionStartedEventDto evt, CancellationToken ct = default) => Task.CompletedTask;
        public Task NotifySubstitutionCanceledAsync(Guid tournamentId, SubstitutionCanceledEventDto evt, CancellationToken ct = default) => Task.CompletedTask;
        public Task NotifyDraftCompletedAsync(Guid tournamentId, DraftCompletedEventDto evt, CancellationToken ct = default) => Task.CompletedTask;
        public Task NotifyTournamentWebhookAsync(TournamentWebhookEventDto evt, CancellationToken ct = default) => Task.CompletedTask;
        public Task NotifySecuritySettingsChangedAsync(Tournaments.Contracts.Security.PublicSecurityStatusDto settings, CancellationToken ct = default) => Task.CompletedTask;
    }

    private static async Task<(WebApplication App, HttpClient Client, InMemoryUserRepository Users, InMemoryDraftSessionRepository Drafts, InMemoryTournamentRepository Tournaments, InMemoryMatchSeriesRepository Matches, InMemoryInvitationRepository Invites)>
        BuildTestServerAsync()
    {
        var userRepo = new InMemoryUserRepository();
        var inviteRepo = new InMemoryInvitationRepository();
        var recoveryRepo = new InMemoryAccountRecoveryRepository();
        var draftRepo = new InMemoryDraftSessionRepository();
        var tourneyRepo = new InMemoryTournamentRepository();
        var matchRepo = new InMemoryMatchSeriesRepository();
        var securityRepo = new InMemorySystemSecuritySettingsRepository();

        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = Environments.Development
        });

        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Jwt:SecretKey"] = "TestSuiteSuperSecureJwtSigningKeyMinimum32Bytes!",
            ["Jwt:Issuer"] = "TournamentCreator",
            ["Jwt:Audience"] = "TournamentCreatorApp",
            ["Jwt:ExpiryMinutes"] = "60",
            ["AdminSeed:Email"] = "root@tournament.local"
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
            .AddApplicationPart(typeof(TournamentCreator.WebApi.Controllers.v1.DraftController).Assembly);
        builder.Services.AddSignalR(options =>
        {
            options.MaximumReceiveMessageSize = 32 * 1024;
            options.EnableDetailedErrors = false;
        });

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
        builder.Services.AddScoped<ITournamentRealtimeNotifier, NoOpTournamentRealtimeNotifier>();
        builder.Services.AddSingleton<TournamentWebhookStreamService>();
        builder.Services.AddSingleton<IBannerImageValidator, BannerImageValidator>();
        builder.Services.AddScoped<IFileStorageService, NoOpFileStorageService>();
        builder.Services.AddScoped<IProMatchesService, NoOpProMatchesService>();
        builder.Services.AddScoped<IDotaReplayParserService, NoOpDotaReplayParserService>();

        var app = builder.Build();
        app.Urls.Add("http://127.0.0.1:0");
        app.UseExceptionHandler();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapControllers();
        app.MapHub<TournamentDraftHub>("/hubs/v1/tournament-draft");

        await app.StartAsync();
        var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        return (app, client, userRepo, draftRepo, tourneyRepo, matchRepo, inviteRepo);
    }

    [Fact]
    public async Task FallbackPolicy_UnauthenticatedRequests_Return401_WhileExplicitAllowAnonymousSucceeds()
    {
        var (app, client, _, _, _, _, _) = await BuildTestServerAsync();
        await using var _ = app;
        using var __ = client;

        var protectedEndpoints = new[]
        {
            "/api/v1/tournaments",
            $"/api/v1/draft/{Guid.NewGuid()}",
            $"/api/v1/matches/{Guid.NewGuid()}",
            "/api/v1/users",
            "/api/v1/invitations",
            "/api/v1/admin/preferences",
            "/hubs/v1/tournament-draft/negotiate?negotiateVersion=1"
        };

        foreach (var path in protectedEndpoints)
        {
            var response = path.Contains("negotiate", StringComparison.Ordinal)
                ? await client.PostAsync(path, null)
                : await client.GetAsync(path);

            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }

        // Rotas explicitamente marcadas com [AllowAnonymous] devem responder sem 401
        var securityResp = await client.GetAsync("/api/v1/system/security-settings");
        Assert.Equal(HttpStatusCode.OK, securityResp.StatusCode);

        var inviteValidateResp = await client.GetAsync("/api/v1/invitations/validate/codigo-inexistente");
        Assert.Equal(HttpStatusCode.OK, inviteValidateResp.StatusCode);
    }

    [Fact]
    public async Task BolaAndIdorViolations_Return403Forbidden_InsteadOf400()
    {
        var (app, client, userRepo, draftRepo, tourneyRepo, _, _) = await BuildTestServerAsync();
        await using var _ = app;
        using var __ = client;

        var attacker = new User("attacker@dota.local", "hash", "Attacker", UserRole.User);
        var victim = new User("victim@dota.local", "hash", "Victim", UserRole.User);
        await userRepo.AddAsync(attacker);
        await userRepo.AddAsync(victim);

        var tournament = new Tournament(
            "Cup 2026",
            TournamentFormatConfig.Create(TournamentType.DirectPlayoffs, PlayoffFormat.SingleElimination, 4).Value!,
            SeriesConfig.Create(SeriesFormat.Bo1, SeriesFormat.Bo3, SeriesFormat.Bo3).Value!);
        await tourneyRepo.AddAsync(tournament);

        var session = new DraftSession(tournament.Id, 4);
        session.AddPlayerToPool(victim.Id, victim.DisplayName, externalUserId: victim.Id.ToString());
        await draftRepo.AddAsync(session);

        var tokenGen = app.Services.GetRequiredService<IJwtTokenGenerator>();
        var (attackerToken, _) = tokenGen.GenerateToken(attacker);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", attackerToken);

        // 1. BOLA: Atacante tenta remover outro jogador do pool -> deve retornar 403 Forbidden
        var removeResp = await client.DeleteAsync($"/api/v1/draft/{session.Id}/pool/{victim.Id}");
        Assert.Equal(HttpStatusCode.Forbidden, removeResp.StatusCode);

        // 2. BOLA/Privilege: Usuário comum tenta renomear equipe -> deve retornar 403 Forbidden (Role attribute)
        var renameResp = await client.PostAsJsonAsync(
            $"/api/v1/draft/{session.Id}/teams/{session.Teams.First().Id}/rename",
            new RenameTeamRequest("HackedTeam", session.DraftVersion));
        Assert.Equal(HttpStatusCode.Forbidden, renameResp.StatusCode);

        // 3. Domínio BOLA direto: ReplayValidationService lança ForbiddenDomainException
        var validationSvc = new ReplayValidationService();
        var teamA = session.Teams.ElementAt(0);
        var teamB = session.Teams.ElementAt(1);
        Assert.Throws<ForbiddenDomainException>(() =>
            validationSvc.ValidateCallerPermission(attacker.Id, teamA, teamB, isAdmin: false));
    }

    [Fact]
    public async Task DraftConcurrencyConflict_Returns409Conflict_AndInvalidAuthInput_Returns400BadRequest()
    {
        var (app, client, userRepo, draftRepo, tourneyRepo, _, _) = await BuildTestServerAsync();
        await using var _ = app;
        using var __ = client;

        // 1. 400 Bad Request em payload inválido
        var badLoginResp = await client.PostAsJsonAsync("/api/v1/auth/login", new { Email = "", Password = "" });
        Assert.Equal(HttpStatusCode.BadRequest, badLoginResp.StatusCode);

        // 2. 409 Conflict em DraftVersion desatualizada
        var admin = new User("admin@dota.local", "hash", "Admin", UserRole.TournamentAdmin);
        var player = new User("p1@dota.local", "hash", "Player1", UserRole.User);
        await userRepo.AddAsync(admin);
        await userRepo.AddAsync(player);

        var tournament = new Tournament(
            "Concurrency Cup",
            TournamentFormatConfig.Create(TournamentType.DirectPlayoffs, PlayoffFormat.SingleElimination, 4).Value!,
            SeriesConfig.Create(SeriesFormat.Bo1, SeriesFormat.Bo3, SeriesFormat.Bo3).Value!);
        await tourneyRepo.AddAsync(tournament);

        var session = new DraftSession(tournament.Id, 4);
        session.AddPlayerToPool(player.Id, player.DisplayName, externalUserId: player.Id.ToString());
        await draftRepo.AddAsync(session);

        var tokenGen = app.Services.GetRequiredService<IJwtTokenGenerator>();
        var (adminToken, _) = tokenGen.GenerateToken(admin);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var staleVersion = session.DraftVersion + 99;
        var conflictResp = await client.PostAsJsonAsync(
            $"/api/v1/draft/{session.Id}/captains",
            new SelectCaptainRequest(player.Id, staleVersion));
        Assert.Equal(HttpStatusCode.Conflict, conflictResp.StatusCode);
    }

    [Fact]
    public async Task ZeroEmailExposure_ValidateInvitationAndMemberDtoForThirdParties_OmitEmail()
    {
        var inviteRepo = new InMemoryInvitationRepository();
        var adminId = Guid.NewGuid();
        var invitation = new Invitation("sigiloso@dota.local", UserRole.User, adminId, TimeSpan.FromHours(24));
        await inviteRepo.AddAsync(invitation);

        var handler = new ValidateInvitationHandler(inviteRepo);
        var result = await handler.Handle(new ValidateInvitationQuery(invitation.Code), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.True(result.Value.IsValid);
        Assert.Null(typeof(Identity.Contracts.Invitations.ValidateInvitationDto).GetProperty("Email"));

        var user = new User("privado@dota.local", "hash", "PlayerX", UserRole.User);
        var publicMemberDto = user.ToMemberDto(includeSensitiveData: false);
        Assert.Equal(string.Empty, publicMemberDto.Email);
        Assert.Null(publicMemberDto.StatusReason);
    }

    [Fact]
    public void TokenProtectionHelper_And_Pbkdf2PasswordHasher_MeetSecurityStandards()
    {
        var key = TokenProtectionHelper.DeriveKey("MasterSecretForUnitTestingOnly123456!");
        const string rawToken = "abcdef0123456789abcdef0123456789";

        var protectedValue = TokenProtectionHelper.Protect(rawToken, key);
        Assert.StartsWith("v1:", protectedValue);
        Assert.DoesNotContain(rawToken, protectedValue, StringComparison.OrdinalIgnoreCase);

        var unprotected = TokenProtectionHelper.Unprotect(protectedValue, key);
        Assert.Equal(rawToken, unprotected);

        var hasher = new Pbkdf2PasswordHasher();
        var hash = hasher.HashPassword("SenhaSuperSegura!2026");
        var segments = hash.Split(':');
        Assert.Equal(4, segments.Length);
        Assert.Equal("600000", segments[2]);
        Assert.True(hasher.VerifyPassword("SenhaSuperSegura!2026", hash));
        Assert.False(hasher.VerifyPassword("SenhaErrada", hash));
        Assert.False(hasher.VerifyPassword("qualquer", "formato:invalido:nao-numerico:SHA256"));
    }

    [Fact]
    public async Task GlobalExceptionHandler_BadHttpRequestException413_Returns413ProblemDetails()
    {
        var handler = new GlobalExceptionHandler(Microsoft.Extensions.Logging.Abstractions.NullLogger<GlobalExceptionHandler>.Instance);
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();
        context.Request.Path = "/api/v1/tournaments/upload-banner";

        var ex = new BadHttpRequestException("Request body too large.", StatusCodes.Status413PayloadTooLarge);
        var handled = await handler.TryHandleAsync(context, ex, CancellationToken.None);

        Assert.True(handled);
        Assert.Equal(StatusCodes.Status413PayloadTooLarge, context.Response.StatusCode);
    }

    [Fact]
    public async Task DeleteTournamentHandler_BlocksCompletedLockedAndPlayedTournaments_AllowsCleanTournament()
    {
        var tourneyRepo = new InMemoryTournamentRepository();
        var matchRepo = new InMemoryMatchSeriesRepository();
        var draftRepo = new InMemoryDraftSessionRepository();
        var handler = new Tournaments.Application.Features.Tournaments.DeleteTournament.DeleteTournamentHandler(
            tourneyRepo, matchRepo, draftRepo);

        // 1. Torneio com partida já jogada (W.O. / resultado) -> bloqueado
        var playedTournament = new Tournament(
            "Played Cup",
            TournamentFormatConfig.Create(TournamentType.DirectPlayoffs, PlayoffFormat.SingleElimination, 4).Value!,
            SeriesConfig.Create(SeriesFormat.Bo1, SeriesFormat.Bo3, SeriesFormat.Bo3).Value!);
        var teamA = Guid.NewGuid();
        var teamB = Guid.NewGuid();
        playedTournament.AddTeam(teamA, "Team A");
        playedTournament.AddTeam(teamB, "Team B");
        playedTournament.AddTeam(Guid.NewGuid(), "Team C");
        playedTournament.AddTeam(Guid.NewGuid(), "Team D");
        playedTournament.Start();
        await tourneyRepo.AddAsync(playedTournament);

        var series = new MatchSeries(playedTournament.Id, "SF1", SeriesFormat.Bo1, 1);
        series.AssignTeams(teamA, "Team A", teamB, "Team B");
        series.RecordWalkover(teamA);
        await matchRepo.AddAsync(series);

        var exPlayed = await Assert.ThrowsAsync<DomainException>(() =>
            handler.Handle(new Tournaments.Application.Features.Tournaments.DeleteTournament.DeleteTournamentCommand(playedTournament.Id), CancellationToken.None));
        Assert.Contains("Reverta os resultados", exPlayed.Message);

        // 2. Torneio concluído -> bloqueado
        var completedTournament = new Tournament(
            "Completed Cup",
            TournamentFormatConfig.Create(TournamentType.DirectPlayoffs, PlayoffFormat.SingleElimination, 4).Value!,
            SeriesConfig.Create(SeriesFormat.Bo1, SeriesFormat.Bo3, SeriesFormat.Bo3).Value!);
        completedTournament.AddTeam(teamA, "Team A");
        completedTournament.AddTeam(teamB, "Team B");
        completedTournament.AddTeam(Guid.NewGuid(), "Team C");
        completedTournament.AddTeam(Guid.NewGuid(), "Team D");
        completedTournament.Start();
        completedTournament.CrownChampion(teamA, "Team A");
        completedTournament.Complete();
        await tourneyRepo.AddAsync(completedTournament);

        var exCompleted = await Assert.ThrowsAsync<DomainException>(() =>
            handler.Handle(new Tournaments.Application.Features.Tournaments.DeleteTournament.DeleteTournamentCommand(completedTournament.Id), CancellationToken.None));
        Assert.Contains("Torneios concluídos", exCompleted.Message);

        // 3. Torneio sem partidas iniciadas -> permitido
        var cleanTournament = new Tournament(
            "Clean Cup",
            TournamentFormatConfig.Create(TournamentType.DirectPlayoffs, PlayoffFormat.SingleElimination, 4).Value!,
            SeriesConfig.Create(SeriesFormat.Bo1, SeriesFormat.Bo3, SeriesFormat.Bo3).Value!);
        await tourneyRepo.AddAsync(cleanTournament);

        await handler.Handle(new Tournaments.Application.Features.Tournaments.DeleteTournament.DeleteTournamentCommand(cleanTournament.Id), CancellationToken.None);
        Assert.Null(await tourneyRepo.GetByIdAsync(cleanTournament.Id));
    }

    [Fact]
    public async Task LoginHandler_WhenUserHasLegacy100kHash_TransparentlyRehashesTo600kOnLogin()
    {
        var userRepo = new InMemoryUserRepository();
        var hasher = new Pbkdf2PasswordHasher();

        // Simula hash legado com 100.000 iterações
        byte[] legacySalt = System.Security.Cryptography.RandomNumberGenerator.GetBytes(16);
        byte[] legacyHash = System.Security.Cryptography.Rfc2898DeriveBytes.Pbkdf2(
            "SenhaAntiga!123",
            legacySalt,
            100_000,
            System.Security.Cryptography.HashAlgorithmName.SHA256,
            32);
        string legacyStoredHash = $"{Convert.ToHexString(legacyHash)}:{Convert.ToHexString(legacySalt)}:100000:SHA256";

        Assert.True(hasher.NeedsRehash(legacyStoredHash));

        var user = new User("legacy@dota.local", legacyStoredHash, "LegacyPlayer", UserRole.User);
        await userRepo.AddAsync(user);

        var jwtOptions = Microsoft.Extensions.Options.Options.Create(new JwtOptions
        {
            SecretKey = "TestSuiteSuperSecureJwtSigningKeyMinimum32Bytes!",
            Issuer = "TournamentCreator",
            Audience = "TournamentCreatorApp",
            ExpiryMinutes = 60
        });
        var jwtGen = new JwtTokenGenerator(jwtOptions);

        var loginHandler = new Identity.Application.Features.Auth.Login.LoginHandler(userRepo, hasher, jwtGen);
        var loginResult = await loginHandler.Handle(
            new Identity.Application.Features.Auth.Login.LoginCommand("legacy@dota.local", "SenhaAntiga!123"),
            CancellationToken.None);

        Assert.True(loginResult.IsSuccess);
        var updatedUser = await userRepo.GetByIdAsync(user.Id);
        Assert.NotNull(updatedUser);
        Assert.False(hasher.NeedsRehash(updatedUser!.PasswordHash));
        Assert.Equal("600000", updatedUser.PasswordHash.Split(':')[2]);
        Assert.True(hasher.VerifyPassword("SenhaAntiga!123", updatedUser.PasswordHash));
    }

    [Fact]
    public async Task RegistrationAndDraftLifecycle_EnforcesMinPlayersExitsAndGlobalLocks()
    {
        var tourneyRepo = new InMemoryTournamentRepository();
        var draftRepo = new InMemoryDraftSessionRepository();
        var securityRepo = new InMemorySystemSecuritySettingsRepository();
        var notifier = new NoOpTournamentRealtimeNotifier();

        var tournament = new Tournament(
            "Lifecycle Cup",
            TournamentFormatConfig.Create(TournamentType.DirectPlayoffs, PlayoffFormat.SingleElimination, 4).Value!,
            SeriesConfig.Create(SeriesFormat.Bo1, SeriesFormat.Bo3, SeriesFormat.Bo3).Value!);
        var session = new DraftSession(tournament.Id, 4);
        tournament.OpenRegistrations();
        await tourneyRepo.AddAsync(tournament);
        await draftRepo.AddAsync(session);

        var closeHandler = new Tournaments.Application.Features.Tournaments.CloseRegistrations.CloseRegistrationsHandler(
            tourneyRepo, draftRepo, securityRepo);
        var openHandler = new Tournaments.Application.Features.Tournaments.OpenRegistrations.OpenRegistrationsHandler(
            tourneyRepo, draftRepo, securityRepo);
        var removeHandler = new Tournaments.Application.Features.Draft.RemovePlayerFromPool.RemovePlayerFromPoolHandler(
            draftRepo, tourneyRepo, notifier, securityRepo);

        // 1. Não permite fechar inscrições e abrir Draft com 0 ou < 20 jogadores (4 times x 5)
        var exZero = await Assert.ThrowsAsync<DomainException>(() =>
            closeHandler.Handle(new Tournaments.Application.Features.Tournaments.CloseRegistrations.CloseRegistrationsCommand(tournament.Id), CancellationToken.None));
        Assert.Contains("20 jogadores", exZero.Message);

        // Adiciona 19 jogadores -> ainda deve bloquear
        var players = new List<Guid>();
        for (int i = 1; i <= 19; i++)
        {
            var pid = Guid.NewGuid();
            players.Add(pid);
            session.AddPlayerToPool(pid, $"Player_{i}", externalUserId: pid.ToString());
        }
        await draftRepo.UpdateAsync(session);

        await Assert.ThrowsAsync<DomainException>(() =>
            closeHandler.Handle(new Tournaments.Application.Features.Tournaments.CloseRegistrations.CloseRegistrationsCommand(tournament.Id), CancellationToken.None));

        // 2. Adiciona o 20º jogador + trava global LockDraftPicks -> deve bloquear abertura do Draft
        var p20 = Guid.NewGuid();
        players.Add(p20);
        session.AddPlayerToPool(p20, "Player_20", externalUserId: p20.ToString());
        await draftRepo.UpdateAsync(session);

        var settings = await securityRepo.GetAsync();
        settings.Update(false, false, false, lockDraftPicks: true, false, "Draft travado", "Root");
        await securityRepo.UpdateAsync(settings);

        await Assert.ThrowsAsync<DomainException>(() =>
            closeHandler.Handle(new Tournaments.Application.Features.Tournaments.CloseRegistrations.CloseRegistrationsCommand(tournament.Id), CancellationToken.None));

        // Libera trava -> fecha inscrições com sucesso (Status = Drafting)
        settings.Update(false, false, false, lockDraftPicks: false, false, null, "Root");
        await securityRepo.UpdateAsync(settings);

        var closedDto = await closeHandler.Handle(
            new Tournaments.Application.Features.Tournaments.CloseRegistrations.CloseRegistrationsCommand(tournament.Id),
            CancellationToken.None);
        Assert.Equal("Drafting", closedDto.Status);

        // 3. Em Status = Drafting, jogador comum NÃO pode mais sair sozinho
        await Assert.ThrowsAsync<DomainException>(() =>
            removeHandler.Handle(
                new Tournaments.Application.Features.Draft.RemovePlayerFromPool.RemovePlayerFromPoolCommand(
                    session.Id, p20, p20.ToString(), IsAdmin: false),
                CancellationToken.None));

        // 4. Em Status = Drafting com exatamente 20 jogadores, Admin NÃO pode remover abaixo do mínimo (20)
        var exAdminBelowMin = await Assert.ThrowsAsync<DomainException>(() =>
            removeHandler.Handle(
                new Tournaments.Application.Features.Draft.RemovePlayerFromPool.RemovePlayerFromPoolCommand(
                    session.Id, p20, "admin-id", IsAdmin: true),
                CancellationToken.None));
        Assert.Contains("Reabra as inscrições ou adicione um novo jogador", exAdminBelowMin.Message);

        // 4.1 Se Admin adicionar um 21º jogador, então pode remover 1 (mantendo 20)
        var p21 = Guid.NewGuid();
        session.AddPlayerToPool(p21, "Player_21", externalUserId: p21.ToString());
        await draftRepo.UpdateAsync(session);

        await removeHandler.Handle(
            new Tournaments.Application.Features.Draft.RemovePlayerFromPool.RemovePlayerFromPoolCommand(
                session.Id, p21, "admin-id", IsAdmin: true),
            CancellationToken.None);

        // 4.2 Validação direta no Domínio: se houver menos de 16 na pool após escolher 4 capitães, AdvanceToCaptainOrderSelection bloqueia
        var shortSession = new DraftSession(Guid.NewGuid(), 4);
        var shortPlayers = Enumerable.Range(1, 19).Select(_ => Guid.NewGuid()).ToList();
        foreach (var sp in shortPlayers)
            shortSession.AddPlayerToPool(sp, $"Short_{sp:N}", externalUserId: sp.ToString());
        for (int i = 0; i < 4; i++)
            shortSession.SelectCaptain(shortPlayers[i], shortSession.DraftVersion);

        var exMinPool = Assert.Throws<DomainException>(() => shortSession.AdvanceToCaptainOrderSelection(shortSession.DraftVersion));
        Assert.Contains("Jogadores insuficientes", exMinPool.Message);

        // 5. Na sessão válida com 20 jogadores, seleciona 4 capitães e avança -> OpenRegistrations agora bloqueia reabrir
        for (int i = 0; i < 4; i++)
        {
            session.SelectCaptain(players[i], session.DraftVersion);
        }
        session.AdvanceToCaptainOrderSelection(session.DraftVersion);
        await draftRepo.UpdateAsync(session);

        var exReopen = await Assert.ThrowsAsync<DomainException>(() =>
            openHandler.Handle(new Tournaments.Application.Features.Tournaments.OpenRegistrations.OpenRegistrationsCommand(tournament.Id), CancellationToken.None));
        Assert.Contains("Não é possível reabrir", exReopen.Message);

        // 6. Enquanto RegistrationOpen, SelectCaptainHandler e AdvanceToCaptainOrderSelectionHandler bloqueiam início do draft
        var regOpenTournament = new Tournament(
            "Still Open Cup",
            TournamentFormatConfig.Create(TournamentType.DirectPlayoffs, PlayoffFormat.SingleElimination, 4).Value!,
            SeriesConfig.Create(SeriesFormat.Bo1, SeriesFormat.Bo3, SeriesFormat.Bo3).Value!);
        var regOpenSession = new DraftSession(regOpenTournament.Id, 4);
        var capCandidate = Guid.NewGuid();
        regOpenSession.AddPlayerToPool(capCandidate, "CapCandidate", externalUserId: capCandidate.ToString());
        regOpenTournament.OpenRegistrations();
        await tourneyRepo.AddAsync(regOpenTournament);
        await draftRepo.AddAsync(regOpenSession);

        var selectCapHandler = new Tournaments.Application.Features.Draft.SelectCaptain.SelectCaptainHandler(
            draftRepo, notifier, securityRepo, tourneyRepo);
        var advanceHandler = new Tournaments.Application.Features.Draft.AdvanceToCaptainOrderSelection.AdvanceToCaptainOrderSelectionHandler(
            draftRepo, notifier, securityRepo, tourneyRepo);

        var exCap = await Assert.ThrowsAsync<DomainException>(() =>
            selectCapHandler.Handle(new Tournaments.Application.Features.Draft.SelectCaptain.SelectCaptainCommand(
                regOpenSession.Id, capCandidate, regOpenSession.DraftVersion), CancellationToken.None));
        Assert.Contains("Iniciar Draft", exCap.Message);

        var exAdv = await Assert.ThrowsAsync<DomainException>(() =>
            advanceHandler.Handle(new Tournaments.Application.Features.Draft.AdvanceToCaptainOrderSelection.AdvanceToCaptainOrderSelectionCommand(
                regOpenSession.Id, regOpenSession.DraftVersion), CancellationToken.None));
        Assert.Contains("Iniciar Draft", exAdv.Message);
    }

    [Fact]
    public async Task AuthSecurityAuditFixes_ShouldEnforceHardeningAcrossAllVectors()
    {
        // 1. Pbkdf2PasswordHasher: bloqueia senha > 1024 chars e algoritmos fora da allowlist
        var hasher = new Identity.Infrastructure.Security.Pbkdf2PasswordHasher();
        var oversized = new string('A', 1025);
        Assert.Throws<ArgumentException>(() => hasher.HashPassword(oversized));
        var validHash = hasher.HashPassword("SenhaForte!123");
        Assert.False(hasher.VerifyPassword(oversized, validHash));
        var md5SpoofHash = validHash.Replace(":SHA256", ":MD5", StringComparison.Ordinal);
        Assert.False(hasher.VerifyPassword("SenhaForte!123", md5SpoofHash));

        // 2. ProductionSecurityValidator: rejeita segredo JWT repetitivo / baixa entropia e senha AdminSeed < 12 chars
        Assert.Throws<InvalidOperationException>(() =>
            TournamentCreator.WebApi.Services.ProductionSecurityValidator.ValidateJwtSecret(
                new string('a', 40), isDevelopment: false));
        Assert.Throws<InvalidOperationException>(() =>
            TournamentCreator.WebApi.Services.ProductionSecurityValidator.ValidateAdminSeedPassword(
                "Short123!", isDevelopment: false));

        // 3. JwtQueryTokenExtractor: exige versão numérica (v1, v2) e rejeita /api/vfoo/...
        var ctxBadVer = new Microsoft.AspNetCore.Http.DefaultHttpContext();
        ctxBadVer.Request.Method = "GET";
        ctxBadVer.Request.Path = "/api/vfoo/tournaments/events";
        ctxBadVer.Request.QueryString = new Microsoft.AspNetCore.Http.QueryString("?access_token=abc");
        Assert.False(Identity.Infrastructure.Security.JwtQueryTokenExtractor.TryExtractRealtimeToken(ctxBadVer.Request, out _));

        // 4. User.SetRoles e UpdateUserRolesValidator: rejeitam enums indefinidos (ex: 999)
        var roleUser = new Identity.Domain.Entities.User("role@dota.local", "hash", "RoleUser");
        Assert.Throws<DomainException>(() => roleUser.SetRoles(new[] { (Identity.Domain.Enums.DotaRole)999 }, null));
        var roleValidator = new Identity.Application.Features.Auth.UpdateRoles.UpdateUserRolesValidator();
        var valResult = await roleValidator.ValidateAsync(
            new Identity.Application.Features.Auth.UpdateRoles.UpdateUserRolesCommand(
                new[] { (Identity.Domain.Enums.DotaRole)999 }, null));
        Assert.False(valResult.IsValid);

        // 5. PreviewSteamHandler: não vaza DisplayName do dono quando Steam já está vinculada
        var userRepo = new InMemoryUserRepository();
        var owner = new Identity.Domain.Entities.User("owner@dota.local", "hash", "SecretOwnerNick");
        owner.LinkSteamAccount(76561198032934031ul, "SteamOwner");
        await userRepo.AddAsync(owner);

        var previewHandler = new Identity.Application.Features.Auth.PreviewSteam.PreviewSteamHandler(
            userRepo,
            new StubOpenDotaService(),
            new StubAnonUserService());
        var previewRes = await previewHandler.Handle(
            new Identity.Application.Features.Auth.PreviewSteam.PreviewSteamQuery("76561198032934031"),
            CancellationToken.None);
        Assert.True(previewRes.IsSuccess);
        Assert.True(previewRes.Value.IsAlreadyInUse);
        Assert.DoesNotContain("SecretOwnerNick", previewRes.Value.AlreadyInUseMessage ?? string.Empty);

        // 6. ApproveSteamUnlockHandler / RejectSteamUnlockHandler: bloqueiam TournamentAdmin
        var tAdmin = new Identity.Domain.Entities.User("tadmin@dota.local", "hash", "TAdmin", Identity.Domain.Enums.UserRole.TournamentAdmin);
        await userRepo.AddAsync(tAdmin);
        var recoveryRepo = new InMemoryRecoveryRepoForAppSec();
        var unlockReq = new Identity.Domain.Entities.AccountRecoveryToken(
            owner.Id, owner.Email, Identity.Domain.Enums.RecoveryTokenType.SteamUnlockRequest, TimeSpan.FromDays(7));
        await recoveryRepo.AddAsync(unlockReq);

        var tAdminSvc = new StubAuthUserService(tAdmin.Id, tAdmin.Email, "TournamentAdmin");
        var approveHandler = new Identity.Application.Features.Auth.ApproveSteamUnlock.ApproveSteamUnlockHandler(
            userRepo, recoveryRepo, tAdminSvc);
        var rejectHandler = new Identity.Application.Features.Auth.RejectSteamUnlock.RejectSteamUnlockHandler(
            userRepo, recoveryRepo, tAdminSvc);

        Assert.True((await approveHandler.Handle(
            new Identity.Application.Features.Auth.ApproveSteamUnlock.ApproveSteamUnlockCommand(unlockReq.Id),
            CancellationToken.None)).IsFailure);
        Assert.True((await rejectHandler.Handle(
            new Identity.Application.Features.Auth.RejectSteamUnlock.RejectSteamUnlockCommand(unlockReq.Id, "nope"),
            CancellationToken.None)).IsFailure);

        // 7. ResetPasswordHandler: atualiza PasswordChangedAtUtc e invalida IUserAuthStateCache
        var resetToken = new Identity.Domain.Entities.AccountRecoveryToken(
            owner.Id, owner.Email, Identity.Domain.Enums.RecoveryTokenType.PasswordReset, TimeSpan.FromHours(1));
        await recoveryRepo.AddAsync(resetToken);
        var authCache = new Identity.Infrastructure.Security.MemoryUserAuthStateCache(
            new Microsoft.Extensions.Caching.Memory.MemoryCache(new Microsoft.Extensions.Caching.Memory.MemoryCacheOptions()));
        // Pré-aquece cache
        await authCache.GetOrLoadAsync(owner.Id, _ => Task.FromResult(new Identity.Application.Common.Interfaces.UserAuthSnapshot(true, true, "User")));

        var resetHandler = new Identity.Application.Features.Auth.ResetPassword.ResetPasswordHandler(
            userRepo, recoveryRepo, hasher, authStateCache: authCache);
        var resetRes = await resetHandler.Handle(
            new Identity.Application.Features.Auth.ResetPassword.ResetPasswordCommand(resetToken.Token, "NovaSenha!123", "NovaSenha!123"),
            CancellationToken.None);
        Assert.True(resetRes.IsSuccess);
        var reloadedOwner = await userRepo.GetByIdAsync(owner.Id);
        Assert.NotNull(reloadedOwner?.PasswordChangedAtUtc);
    }

    private sealed class StubOpenDotaService : Identity.Application.Common.Interfaces.IOpenDotaProfileService
    {
        public Task<Identity.Contracts.Steam.DotaProfileLookupResult?> FetchProfileAsync(ulong steamId, CancellationToken ct = default) =>
            Task.FromResult<Identity.Contracts.Steam.DotaProfileLookupResult?>(
                new Identity.Contracts.Steam.DotaProfileLookupResult(steamId, "SteamOwner", null, 50, null));
        public Task<ulong> ResolveSteamIdAsync(string identifierOrUrl, CancellationToken ct = default) =>
            Task.FromResult(ulong.TryParse(identifierOrUrl, out var id) ? id : 0ul);
    }

    private sealed class StubAnonUserService : Identity.Application.Common.Interfaces.ICurrentUserService
    {
        public Guid? UserId => null;
        public string? Email => null;
        public string? Role => null;
        public bool IsAuthenticated => false;
        public bool IsSuperAdmin => false;
        public bool IsTournamentAdmin => false;
    }

    private sealed class StubAuthUserService(Guid userId, string email, string role) : Identity.Application.Common.Interfaces.ICurrentUserService
    {
        public Guid? UserId => userId;
        public string? Email => email;
        public string? Role => role;
        public bool IsAuthenticated => true;
        public bool IsSuperAdmin => string.Equals(role, "SuperAdmin", StringComparison.OrdinalIgnoreCase);
        public bool IsTournamentAdmin => IsSuperAdmin || string.Equals(role, "TournamentAdmin", StringComparison.OrdinalIgnoreCase);
    }

    private sealed class InMemoryRecoveryRepoForAppSec : Identity.Domain.Repositories.IAccountRecoveryRepository
    {
        private readonly List<Identity.Domain.Entities.AccountRecoveryToken> _items = [];
        public Task<Identity.Domain.Entities.AccountRecoveryToken?> GetByIdAsync(Guid id, CancellationToken ct = default) =>
            Task.FromResult(_items.FirstOrDefault(x => x.Id == id));
        public Task<Identity.Domain.Entities.AccountRecoveryToken?> GetByTokenAsync(string token, CancellationToken ct = default) =>
            Task.FromResult(_items.FirstOrDefault(x => string.Equals(x.Token, token, StringComparison.OrdinalIgnoreCase)));
        public Task<IReadOnlyList<Identity.Domain.Entities.AccountRecoveryToken>> GetAllAsync(CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<Identity.Domain.Entities.AccountRecoveryToken>>(_items.ToList());
        public Task AddAsync(Identity.Domain.Entities.AccountRecoveryToken token, CancellationToken ct = default)
        {
            _items.Add(token);
            return Task.CompletedTask;
        }
        public Task UpdateAsync(Identity.Domain.Entities.AccountRecoveryToken token, CancellationToken ct = default) =>
            Task.CompletedTask;
    }
}
