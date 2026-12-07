using BuildingBlocks.Domain;
using Identity.Application.Features.Auth.GetRecoveryRequests;
using Identity.Domain.Entities;
using Identity.Domain.Enums;
using Identity.Infrastructure.Repositories;
using Identity.Infrastructure.Security;
using Identity.Infrastructure.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using Tournaments.Application.Features.Draft;
using Tournaments.Application.Features.Tournaments.AdvanceToPlayoffs;
using Tournaments.Application.Features.Tournaments.GetTournamentById;
using Tournaments.Application.Features.Tournaments.GetTournaments;
using Tournaments.Application.Features.Tournaments.RevertToGroupStage;
using Tournaments.Domain.Entities;
using Tournaments.Domain.Enums;
using Tournaments.Domain.Repositories;
using Tournaments.Domain.ValueObjects;
using Tournaments.Infrastructure.Repositories;
using Xunit;

namespace Tournaments.UnitTests;

public class CrossAuditIntegrationTests
{
    private sealed class CountingDraftSessionRepository : IDraftSessionRepository
    {
        private readonly InMemoryDraftSessionRepository _inner = new();
        public int GetByIdCalls { get; private set; }
        public int GetByIdsCalls { get; private set; }

        public Task<DraftSession?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
        {
            GetByIdCalls++;
            return _inner.GetByIdAsync(id, cancellationToken);
        }

        public Task<DraftSession?> GetByTournamentIdAsync(Guid tournamentId, CancellationToken cancellationToken = default)
            => _inner.GetByTournamentIdAsync(tournamentId, cancellationToken);

        public Task<IReadOnlyList<DraftSession>> GetAllAsync(CancellationToken cancellationToken = default)
            => _inner.GetAllAsync(cancellationToken);

        public Task<IReadOnlyDictionary<Guid, DraftSession>> GetByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken = default)
        {
            GetByIdsCalls++;
            return _inner.GetByIdsAsync(ids, cancellationToken);
        }

        public Task AddAsync(DraftSession session, CancellationToken cancellationToken = default)
            => _inner.AddAsync(session, cancellationToken);

        public Task UpdateAsync(DraftSession session, CancellationToken cancellationToken = default)
            => _inner.UpdateAsync(session, cancellationToken);

        public Task DeleteAsync(DraftSession session, CancellationToken cancellationToken = default)
            => _inner.DeleteAsync(session, cancellationToken);
    }

    [Theory]
    [InlineData("GET", "/hubs/v1/tournament-draft/negotiate", true)]
    [InlineData("POST", "/hubs/v1/tournament-draft/negotiate", true)]
    [InlineData("GET", "/api/v1/tournaments/events", true)]
    [InlineData("GET", "/api/v1/tournaments/d304e87a-0add-4a3d-adf7-175a8a825b4d/events", true)]
    [InlineData("POST", "/api/v1/tournaments/events", false)]
    [InlineData("GET", "/api/v1/tournaments", false)]
    [InlineData("GET", "/api/v1/tournaments/not-a-guid/events", false)]
    [InlineData("GET", "/api/v1/auth/me", false)]
    public void JwtQueryTokenExtractor_ExtractsOnlyForSignalRAndTournamentSseGetRoutes(
        string method,
        string path,
        bool expectedAllowed)
    {
        var context = new DefaultHttpContext();
        context.Request.Method = method;
        context.Request.Path = path;
        context.Request.QueryString = new QueryString("?access_token=fake.jwt.token");

        bool extracted = JwtQueryTokenExtractor.TryExtractRealtimeToken(context.Request, out var token);
        Assert.Equal(expectedAllowed, extracted);
        if (expectedAllowed)
        {
            Assert.Equal("fake.jwt.token", token);
        }
        else
        {
            Assert.Equal(string.Empty, token);
        }
    }

    [Fact]
    public async Task GetTournaments_And_GetTournamentById_And_DraftSnapshotMapper_CountAllParticipantsWithoutNPlus1OrDoubleCaptainBug()
    {
        var tourneyRepo = new InMemoryTournamentRepository();
        var countingDraftRepo = new CountingDraftSessionRepository();

        // 1. Teste de contagem exata (sem duplicar capitães e sem perder inscritos alocados)
        var t1 = new Tournament(
            "Batch Cup 1",
            TournamentFormatConfig.Create(TournamentType.DirectPlayoffs, PlayoffFormat.SingleElimination, 4).Value!,
            SeriesConfig.Create(SeriesFormat.Bo1, SeriesFormat.Bo3, SeriesFormat.Bo3).Value!);
        var s1 = new DraftSession(t1.Id, 4);
        t1.AssignDraftSession(s1.Id);
        t1.OpenRegistrations();

        // Inscreve apenas 16 jogadores (abaixo do mínimo de 20) e escolhe 4 capitães:
        // Antes do fix, DraftSnapshotMapper contava 12 + 4*(1+1) = 20 (falso positivo)!
        var sixteenPlayers = Enumerable.Range(1, 16).Select(_ => Guid.NewGuid()).ToList();
        foreach (var pid in sixteenPlayers)
            s1.AddPlayerToPool(pid, $"P_{pid:N}", externalUserId: pid.ToString());
        for (int i = 0; i < 4; i++)
            s1.SelectCaptain(sixteenPlayers[i], s1.DraftVersion);

        var snap16 = DraftSnapshotMapper.ToSnapshotDto(s1);
        Assert.False(snap16.CanStartDraft); // 16 < 20!

        // Adiciona os 4 faltantes -> total = 20 (16 na pool + 4 capitães nos times)
        for (int i = 17; i <= 20; i++)
        {
            var pid = Guid.NewGuid();
            s1.AddPlayerToPool(pid, $"P_{i}", externalUserId: pid.ToString());
        }

        var snap20 = DraftSnapshotMapper.ToSnapshotDto(s1);
        Assert.True(snap20.CanStartDraft);

        await tourneyRepo.AddAsync(t1);
        await countingDraftRepo.AddAsync(s1);

        var t2 = new Tournament(
            "Batch Cup 2",
            TournamentFormatConfig.Create(TournamentType.DirectPlayoffs, PlayoffFormat.SingleElimination, 4).Value!,
            SeriesConfig.Create(SeriesFormat.Bo1, SeriesFormat.Bo3, SeriesFormat.Bo3).Value!);
        var s2 = new DraftSession(t2.Id, 4);
        t2.AssignDraftSession(s2.Id);
        await tourneyRepo.AddAsync(t2);
        await countingDraftRepo.AddAsync(s2);

        // 2. GetTournamentsHandler deve fazer 1 chamada batch (GetByIdsAsync) e 0 chamadas N+1 (GetByIdAsync)
        var listHandler = new GetTournamentsHandler(tourneyRepo, countingDraftRepo);
        var list = await listHandler.Handle(new GetTournamentsQuery(null), CancellationToken.None);

        Assert.Equal(0, countingDraftRepo.GetByIdCalls);
        Assert.Equal(1, countingDraftRepo.GetByIdsCalls);

        var dto1 = list.First(x => x.Id == t1.Id);
        Assert.Equal(20, dto1.RegisteredPlayerCount); // 20 participantes totais (não 16!)
        Assert.Equal(20, dto1.MinRequiredPlayers);

        // 3. GetTournamentByIdHandler também preserva 20 participantes totais enquanto expõe os 16 restantes na pool
        var byIdHandler = new GetTournamentByIdHandler(tourneyRepo, countingDraftRepo);
        var byIdDto = await byIdHandler.Handle(new GetTournamentByIdQuery(t1.Id), CancellationToken.None);
        Assert.NotNull(byIdDto);
        Assert.Equal(20, byIdDto!.RegisteredPlayerCount);
        Assert.True(byIdDto.CanStartDraft);
        Assert.Equal(16, byIdDto.DraftPlayerPool!.Count);
    }

    [Fact]
    public async Task GetRecoveryRequestsHandler_NeverExposesSteamUnlockToken_AndBlocksTokenSearchOracle()
    {
        var userRepo = new InMemoryUserRepository();
        var recoveryRepo = new InMemoryAccountRecoveryRepository();
        var rootOpts = Options.Create(new RootOwnerOptions { Email = "root@dota.local" });
        var rootService = new RootOwnerService(rootOpts);

        var rootUser = new User("root@dota.local", "hash", "RootAdmin", UserRole.SuperAdmin);
        var player = new User("player@dota.local", "hash", "DotaPlayer", UserRole.User);
        await userRepo.AddAsync(rootUser);
        await userRepo.AddAsync(player);

        var steamToken = new AccountRecoveryToken(player.Id, player.Email, RecoveryTokenType.SteamUnlockRequest, TimeSpan.FromDays(7));
        var resetToken = new AccountRecoveryToken(player.Id, player.Email, RecoveryTokenType.PasswordReset, TimeSpan.FromHours(1));
        await recoveryRepo.AddAsync(steamToken);
        await recoveryRepo.AddAsync(resetToken);

        var currentRoot = new FakeCurrentUser(rootUser.Id, "SuperAdmin");
        var handler = new GetRecoveryRequestsHandler(recoveryRepo, userRepo, currentRoot, rootService);

        // 1. Busca por fragmento do token secreto deve retornar vazio (sem token search oracle)
        var fragment = resetToken.Token[..12];
        var searchRes = await handler.Handle(new GetRecoveryRequestsQuery(fragment), CancellationToken.None);
        Assert.Empty(searchRes);

        // 2. RecoveryRequestAdminDto não possui mais campos Token nem ActionUrl (zero vazamento)
        var all = await handler.Handle(new GetRecoveryRequestsQuery(null), CancellationToken.None);
        var steamDto = all.Single(x => x.Id == steamToken.Id);
        Assert.Null(typeof(Identity.Contracts.Auth.RecoveryRequestAdminDto).GetProperty("Token"));
        Assert.Null(typeof(Identity.Contracts.Auth.RecoveryRequestAdminDto).GetProperty("ActionUrl"));
        Assert.Equal("SteamUnlockRequest", steamDto.Type);
    }

    [Fact]
    public async Task AdvanceAndRevertPlayoffs_RespectGlobalResultSubmissionLock()
    {
        var tourneyRepo = new InMemoryTournamentRepository();
        var matchRepo = new InMemoryMatchSeriesRepository();
        var securityRepo = new InMemorySystemSecuritySettingsRepository();

        var settings = await securityRepo.GetAsync();
        settings.Update(lockResultSubmission: true, false, false, false, false, "Resultados travados globalmente", "Root");
        await securityRepo.UpdateAsync(settings);

        var advHandler = new AdvanceToPlayoffsHandler(tourneyRepo, matchRepo, null, securityRepo);
        var revHandler = new RevertToGroupStageHandler(tourneyRepo, matchRepo, securityRepo);

        await Assert.ThrowsAsync<DomainException>(() =>
            advHandler.Handle(new AdvanceToPlayoffsCommand(Guid.NewGuid()), CancellationToken.None));

        await Assert.ThrowsAsync<DomainException>(() =>
            revHandler.Handle(new RevertToGroupStageCommand(Guid.NewGuid()), CancellationToken.None));
    }

    private sealed class FakeCurrentUser(Guid userId, string role) : Identity.Application.Common.Interfaces.ICurrentUserService
    {
        public Guid? UserId => userId;
        public string? Email => null;
        public string? Role => role;
        public bool IsAuthenticated => true;
        public bool IsSuperAdmin => role == "SuperAdmin";
        public bool IsTournamentAdmin => role is "SuperAdmin" or "TournamentAdmin";
    }
}
