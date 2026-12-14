using System.Security.Claims;
using BuildingBlocks.Domain;
using Identity.Application.Common.Interfaces;
using Identity.Application.Features.Auth.UnlockSteam;
using Identity.Domain.Entities;
using Identity.Domain.Enums;
using Identity.Infrastructure.Repositories;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging.Abstractions;
using TournamentCreator.WebApi.Hubs.v1;
using Tournaments.Application.Common.Interfaces;
using Tournaments.Application.Features.Draft.AddLatePlayerToPool;
using Tournaments.Application.Features.Draft.AllocateReserve;
using Tournaments.Application.Features.Draft.CancelSubstitution;
using Tournaments.Application.Features.Draft.CompleteDraft;
using Tournaments.Application.Features.Draft.ConfirmSubstitution;
using Tournaments.Application.Features.Draft.FinalizeCaptainOrder;
using Tournaments.Application.Features.Draft.PickStarterPlayer;
using Tournaments.Application.Features.Draft.RemoveCaptain;
using Tournaments.Application.Features.Draft.RemoveReserve;
using Tournaments.Application.Features.Draft.RenameTeam;
using Tournaments.Application.Features.Draft.SelectCaptain;
using Tournaments.Application.Features.Draft.StartSubstitution;
using Tournaments.Application.Features.Matches.RecordManualResult;
using Tournaments.Application.Features.Matches.RecordWalkover;
using Tournaments.Application.Features.Matches.RemoveLastGame;
using Tournaments.Application.Features.Matches.RollbackMatchSeries;
using Tournaments.Application.Features.Matches.UpdateGameResult;
using Tournaments.Application.Features.Matches.UpdateGameWalkover;
using Tournaments.Application.Features.Matches.UploadMatchReplay;
using Tournaments.Contracts.Draft;
using Tournaments.Contracts.Tournaments;
using Tournaments.Domain.Entities;
using Tournaments.Domain.Enums;
using Tournaments.Domain.ValueObjects;
using Tournaments.Infrastructure.Repositories;
using Xunit;

namespace Tournaments.UnitTests;

public class Wave4PermissionHardeningTests
{
    private static Tournament CreateStartedTournament(TournamentStatus targetStatus = TournamentStatus.GroupStage)
    {
        var format = TournamentFormatConfig.Create(
            TournamentType.GroupStageAndPlayoffs,
            PlayoffFormat.SingleElimination,
            4,
            1).Value;
        var seriesConfig = SeriesConfig.Create(
            SeriesFormat.Bo1,
            SeriesFormat.Bo3,
            SeriesFormat.Bo5).Value;

        var tournament = new Tournament("Copa Hardening", format, seriesConfig);
        var t1 = Guid.NewGuid();
        var t2 = Guid.NewGuid();
        var t3 = Guid.NewGuid();
        var t4 = Guid.NewGuid();
        tournament.AddTeam(t1, "Team 1");
        tournament.AddTeam(t2, "Team 2");
        tournament.AddTeam(t3, "Team 3");
        tournament.AddTeam(t4, "Team 4");
        tournament.Start();

        if (targetStatus == TournamentStatus.Playoffs)
        {
            tournament.GeneratePlayoffs();
        }
        else if (targetStatus == TournamentStatus.Completed)
        {
            tournament.GeneratePlayoffs();
            tournament.CrownChampion(t1, "Team 1");
            tournament.Complete();
        }

        return tournament;
    }

    private static MatchSeries CreateAssignedSeries(Guid tournamentId, string slotCode, SeriesFormat format, TournamentTeam teamA, TournamentTeam teamB)
    {
        var series = new MatchSeries(tournamentId, slotCode, format);
        series.AssignTeams(teamA.Id, teamA.Name, teamB.Id, teamB.Name);
        return series;
    }

    [Fact]
    public void ReplayValidation_CaptainCannotOverwriteExistingGame()
    {
        var validation = new ReplayValidationService();
        var tournament = CreateStartedTournament(TournamentStatus.GroupStage);
        var teams = tournament.Teams.ToList();
        var series = CreateAssignedSeries(tournament.Id, "G1-M1", SeriesFormat.Bo3, teams[0], teams[1]);
        series.RecordGameReplay(teams[0].Id, 1800, 20, 10, 1001);

        var ex = Assert.Throws<ForbiddenDomainException>(() =>
            validation.ValidateSeriesAndTournamentState(series, tournament, requestedGameNumber: 1, isAdmin: false));

        Assert.Contains("Apenas administradores", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ReplayValidation_CaptainCannotModifyCompletedSeries()
    {
        var validation = new ReplayValidationService();
        var tournament = CreateStartedTournament(TournamentStatus.GroupStage);
        var teams = tournament.Teams.ToList();
        var series = CreateAssignedSeries(tournament.Id, "G1-M1", SeriesFormat.Bo1, teams[0], teams[1]);
        series.RecordGameReplay(teams[0].Id, 1800, 20, 10, 1001);
        Assert.Equal(MatchSeriesStatus.Completed, series.Status);

        Assert.Throws<ForbiddenDomainException>(() =>
            validation.ValidateSeriesAndTournamentState(series, tournament, requestedGameNumber: 1, isAdmin: false));
    }

    [Fact]
    public void ReplayValidation_CaptainCanSubmitNextPendingGameInActiveSeries()
    {
        var validation = new ReplayValidationService();
        var tournament = CreateStartedTournament(TournamentStatus.GroupStage);
        var teams = tournament.Teams.ToList();
        var series = CreateAssignedSeries(tournament.Id, "G1-M1", SeriesFormat.Bo3, teams[0], teams[1]);
        series.RecordGameReplay(teams[0].Id, 1800, 20, 10, 1001);
        Assert.Equal(MatchSeriesStatus.InProgress, series.Status);

        var exception = Record.Exception(() =>
            validation.ValidateSeriesAndTournamentState(series, tournament, requestedGameNumber: 2, isAdmin: false));

        Assert.Null(exception);
    }

    [Fact]
    public void ReplayValidation_CaptainCannotSubmitGroupMatchAfterPlayoffsStarted()
    {
        var validation = new ReplayValidationService();
        var tournament = CreateStartedTournament(TournamentStatus.Playoffs);
        var teams = tournament.Teams.ToList();
        var groupSeries = CreateAssignedSeries(tournament.Id, "G1-M1", SeriesFormat.Bo3, teams[0], teams[1]);

        var ex = Assert.Throws<DomainException>(() =>
            validation.ValidateSeriesAndTournamentState(groupSeries, tournament, requestedGameNumber: 1, isAdmin: false));

        Assert.Contains("Fase de Grupos", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ReplayValidation_CompletedTournamentBlocksAllReplaySubmissions()
    {
        var validation = new ReplayValidationService();
        var tournament = CreateStartedTournament(TournamentStatus.Completed);
        var teams = tournament.Teams.ToList();
        var series = CreateAssignedSeries(tournament.Id, "GF", SeriesFormat.Bo5, teams[0], teams[1]);
        series.RecordGameReplay(teams[0].Id, 1800, 20, 10, 1001);

        var ex = Assert.Throws<DomainException>(() =>
            validation.ValidateSeriesAndTournamentState(series, tournament, requestedGameNumber: 1, isAdmin: true));

        Assert.Contains("concluído", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ManualAndUpdateGameResult_ShouldRejectCompletedTournament()
    {
        var tournamentRepo = new InMemoryTournamentRepository();
        var matchRepo = new InMemoryMatchSeriesRepository();
        var tournament = CreateStartedTournament(TournamentStatus.Completed);
        await tournamentRepo.AddAsync(tournament);

        var teams = tournament.Teams.ToList();
        var series = CreateAssignedSeries(tournament.Id, "GF", SeriesFormat.Bo5, teams[0], teams[1]);
        series.RecordGameManual(teams[0].Id, 1800, 20, 10);
        await matchRepo.AddAsync(series);

        var manualHandler = new RecordManualResultHandler(matchRepo, tournamentRepo);
        await Assert.ThrowsAsync<DomainException>(() => manualHandler.Handle(
            new RecordManualResultCommand(series.Id, teams[0].Id, 1800, 20, 10), CancellationToken.None));

        var updateHandler = new UpdateGameResultHandler(matchRepo, tournamentRepo);
        await Assert.ThrowsAsync<DomainException>(() => updateHandler.Handle(
            new UpdateGameResultCommand(series.Id, 1, teams[0].Id, 1900, 22, 12), CancellationToken.None));

        var walkoverHandler = new RecordWalkoverHandler(matchRepo, tournamentRepo);
        await Assert.ThrowsAsync<DomainException>(() => walkoverHandler.Handle(
            new RecordWalkoverCommand(series.Id, teams[0].Id), CancellationToken.None));

        var updateWalkoverHandler = new UpdateGameWalkoverHandler(matchRepo, tournamentRepo);
        await Assert.ThrowsAsync<DomainException>(() => updateWalkoverHandler.Handle(
            new UpdateGameWalkoverCommand(series.Id, 1, teams[0].Id), CancellationToken.None));

        var progressionService = new Tournaments.Application.Common.Services.BracketProgressionService(tournamentRepo, matchRepo);
        var removeLastHandler = new RemoveLastGameHandler(matchRepo, progressionService, tournamentRepo);
        await Assert.ThrowsAsync<DomainException>(() => removeLastHandler.Handle(
            new RemoveLastGameCommand(series.Id), CancellationToken.None));

        var rollbackHandler = new RollbackMatchSeriesHandler(matchRepo, progressionService, tournamentRepo);
        await Assert.ThrowsAsync<DomainException>(() => rollbackHandler.Handle(
            new RollbackMatchSeriesCommand(series.Id), CancellationToken.None));
    }

    [Fact]
    public void User_SetActive_TournamentAdminCannotModifyAnotherTournamentAdmin()
    {
        var actor = new User("admin1@test.com", "hash", "Admin1", UserRole.TournamentAdmin);
        var target = new User("admin2@test.com", "hash", "Admin2", UserRole.TournamentAdmin);
        var superAdmin = new User("super@test.com", "hash", "Super", UserRole.SuperAdmin);

        var ex = Assert.Throws<DomainException>(() => target.SetActive(false, "teste", actor));
        Assert.Contains("SuperAdmin", ex.Message);

        target.SetActive(false, "suspenso", superAdmin);
        Assert.False(target.IsActive);

        Assert.Throws<DomainException>(() => target.SetActive(true, "reativar", actor));
        target.SetActive(true, "reativado", superAdmin);
        Assert.True(target.IsActive);
    }

    [Fact]
    public async Task UnlockSteamHandler_InactiveSuperAdminShouldFail()
    {
        var userRepo = new InMemoryUserRepository();
        var superAdmin = new User("super@test.com", "hash", "Super", UserRole.SuperAdmin);
        var anotherAdmin = new User("super2@test.com", "hash", "Super2", UserRole.SuperAdmin);
        superAdmin.SetActive(false, "desativado", anotherAdmin);

        var player = new User("player@test.com", "hash", "Player1", UserRole.User);
        player.LinkSteamAccount(76561198000000001, "Player1");

        await userRepo.AddAsync(superAdmin);
        await userRepo.AddAsync(player);

        var handler = new UnlockSteamHandler(userRepo, new StubCurrentUserService(superAdmin.Id, "SuperAdmin"));
        var result = await handler.Handle(new UnlockSteamCommand(player.Id), CancellationToken.None);

        Assert.True(result.IsFailure);
        Assert.Contains("desativada", result.Error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task DraftMutationHandlers_ShouldRejectCompletedTournament()
    {
        var tournamentRepo = new InMemoryTournamentRepository();
        var draftRepo = new InMemoryDraftSessionRepository();
        var tournament = CreateStartedTournament(TournamentStatus.Completed);
        await tournamentRepo.AddAsync(tournament);

        var session = new DraftSession(tournament.Id, 4);
        var p1 = Guid.NewGuid();
        var p2 = Guid.NewGuid();
        var p3 = Guid.NewGuid();
        var p4 = Guid.NewGuid();
        var pSub = Guid.NewGuid();
        session.AddPlayerToPool(p1, "Cap1");
        session.AddPlayerToPool(p2, "Cap2");
        session.AddPlayerToPool(p3, "Cap3");
        session.AddPlayerToPool(p4, "Cap4");
        session.AddPlayerToPool(pSub, "Sub1");
        for (int i = 1; i <= 16; i++)
        {
            session.AddPlayerToPool(Guid.NewGuid(), $"PoolPlayer{i}");
        }
        session.SelectCaptain(p1, session.DraftVersion);
        session.SelectCaptain(p2, session.DraftVersion);
        session.SelectCaptain(p3, session.DraftVersion);
        session.SelectCaptain(p4, session.DraftVersion);
        session.AdvanceToCaptainOrderSelection(session.DraftVersion);
        var draftTeams = session.Teams.ToList();
        session.FinalizeCaptainOrder(
            PickOrderType.Manual,
            new[] { draftTeams[0].Id, draftTeams[1].Id, draftTeams[2].Id, draftTeams[3].Id },
            session.DraftVersion);
        await draftRepo.AddAsync(session);

        var notifier = new NoOpTournamentNotifier();

        var lateHandler = new AddLatePlayerToPoolHandler(draftRepo, notifier, tournamentRepository: tournamentRepo);
        await Assert.ThrowsAsync<DomainException>(() => lateHandler.Handle(
            new AddLatePlayerToPoolCommand(session.Id, Guid.NewGuid(), "LatePlayer", null, null, null, null, null, session.DraftVersion),
            CancellationToken.None));

        var startSubHandler = new StartSubstitutionHandler(draftRepo, notifier, tournamentRepository: tournamentRepo);
        await Assert.ThrowsAsync<DomainException>(() => startSubHandler.Handle(
            new StartSubstitutionCommand(session.Id, p1, draftTeams[0].Id, session.DraftVersion),
            CancellationToken.None));

        var confirmSubHandler = new ConfirmSubstitutionHandler(draftRepo, notifier, tournamentRepository: tournamentRepo);
        await Assert.ThrowsAsync<DomainException>(() => confirmSubHandler.Handle(
            new ConfirmSubstitutionCommand(session.Id, pSub, session.DraftVersion),
            CancellationToken.None));
    }

    [Fact]
    public async Task TournamentDraftHub_TournamentAdminCannotJoinOtherUserChannel()
    {
        var adminId = Guid.NewGuid();
        var superAdminId = Guid.NewGuid();
        var hub = new TournamentDraftHub(NullLogger<TournamentDraftHub>.Instance);
        var context = new StubHubCallerContext(adminId, "TournamentAdmin");

        typeof(Hub).GetProperty("Context")!.SetValue(hub, context);

        await Assert.ThrowsAsync<HubException>(() => hub.JoinUserChannel(superAdminId));
    }

    [Fact]
    public async Task RemainingDraftHandlers_RejectCompletedAndCanceledTournaments()
    {
        var completedTournament = CreateStartedTournament(TournamentStatus.Completed);
        var canceledTournament = CreateStartedTournament(TournamentStatus.GroupStage);
        canceledTournament.Cancel();

        var tournamentRepo = new InMemoryTournamentRepository();
        await tournamentRepo.AddAsync(completedTournament);
        await tournamentRepo.AddAsync(canceledTournament);

        var draftRepo = new InMemoryDraftSessionRepository();
        var notifier = new NoOpTournamentNotifier();

        var completedSession = new DraftSession(completedTournament.Id, 4);
        var pSub = Guid.NewGuid();
        completedSession.AddPlayerToPool(pSub, "ReserveCandidate", null, null, null, null, null);
        await draftRepo.AddAsync(completedSession);

        var canceledSession = new DraftSession(canceledTournament.Id, 4);
        var pCap = Guid.NewGuid();
        canceledSession.AddPlayerToPool(pCap, "CaptainCandidate", null, null, null, null, null);
        await draftRepo.AddAsync(canceledSession);

        var firstTeamId = canceledSession.Teams.First().Id;

        var allocateReserveHandler = new AllocateReserveHandler(draftRepo, notifier, tournamentRepository: tournamentRepo);
        await Assert.ThrowsAsync<DomainException>(() => allocateReserveHandler.Handle(
            new AllocateReserveCommand(completedSession.Id, completedSession.Teams.First().Id, pSub, completedSession.DraftVersion),
            CancellationToken.None));

        var removeReserveHandler = new RemoveReserveHandler(draftRepo, notifier, tournamentRepository: tournamentRepo);
        await Assert.ThrowsAsync<DomainException>(() => removeReserveHandler.Handle(
            new RemoveReserveCommand(completedSession.Id, completedSession.Teams.First().Id, pSub, completedSession.DraftVersion),
            CancellationToken.None));

        var cancelSubHandler = new CancelSubstitutionHandler(draftRepo, notifier, tournamentRepository: tournamentRepo);
        await Assert.ThrowsAsync<DomainException>(() => cancelSubHandler.Handle(
            new CancelSubstitutionCommand(completedSession.Id, completedSession.DraftVersion),
            CancellationToken.None));

        var selectCaptainHandler = new SelectCaptainHandler(draftRepo, notifier, tournamentRepository: tournamentRepo);
        await Assert.ThrowsAsync<DomainException>(() => selectCaptainHandler.Handle(
            new SelectCaptainCommand(canceledSession.Id, pCap, canceledSession.DraftVersion, firstTeamId),
            CancellationToken.None));

        var removeCaptainHandler = new RemoveCaptainHandler(draftRepo, notifier, tournamentRepository: tournamentRepo);
        await Assert.ThrowsAsync<DomainException>(() => removeCaptainHandler.Handle(
            new RemoveCaptainCommand(canceledSession.Id, firstTeamId, canceledSession.DraftVersion),
            CancellationToken.None));

        var finalizeOrderHandler = new FinalizeCaptainOrderHandler(draftRepo, notifier, tournamentRepository: tournamentRepo);
        await Assert.ThrowsAsync<DomainException>(() => finalizeOrderHandler.Handle(
            new FinalizeCaptainOrderCommand(canceledSession.Id, PickOrderType.Manual, new[] { firstTeamId }, canceledSession.DraftVersion),
            CancellationToken.None));

        var pickStarterHandler = new PickStarterPlayerHandler(draftRepo, notifier, tournamentRepository: tournamentRepo);
        await Assert.ThrowsAsync<DomainException>(() => pickStarterHandler.Handle(
            new PickStarterPlayerCommand(canceledSession.Id, pCap, canceledSession.DraftVersion),
            CancellationToken.None));

        var completeDraftHandler = new CompleteDraftHandler(draftRepo, tournamentRepo, notifier);
        await Assert.ThrowsAsync<DomainException>(() => completeDraftHandler.Handle(
            new CompleteDraftCommand(canceledSession.Id, canceledSession.DraftVersion),
            CancellationToken.None));

        var renameTeamHandler = new RenameTeamHandler(draftRepo, tournamentRepo, notifier);
        await Assert.ThrowsAsync<DomainException>(() => renameTeamHandler.Handle(
            new RenameTeamCommand(canceledSession.Id, firstTeamId, "Novo Nome", canceledSession.DraftVersion, Guid.NewGuid().ToString(), true),
            CancellationToken.None));
    }

    private sealed class StubCurrentUserService(Guid userId, string role) : ICurrentUserService
    {
        public Guid? UserId => userId;
        public string? Email => "test@test.com";
        public string? Role => role;
        public bool IsAuthenticated => true;
        public bool IsSuperAdmin => role == "SuperAdmin";
        public bool IsTournamentAdmin => role is "SuperAdmin" or "TournamentAdmin";
    }

    private sealed class NoOpTournamentNotifier : ITournamentRealtimeNotifier
    {
        public Task NotifyDraftStateSnapshotAsync(Guid tournamentId, DraftStateSnapshotDto snapshot, CancellationToken ct = default) => Task.CompletedTask;
        public Task NotifySubstitutionStartedAsync(Guid tournamentId, SubstitutionStartedEventDto evt, CancellationToken ct = default) => Task.CompletedTask;
        public Task NotifySubstitutionCanceledAsync(Guid tournamentId, SubstitutionCanceledEventDto evt, CancellationToken ct = default) => Task.CompletedTask;
        public Task NotifyDraftCompletedAsync(Guid tournamentId, DraftCompletedEventDto evt, CancellationToken ct = default) => Task.CompletedTask;
    }

    private sealed class StubHubCallerContext(Guid userId, string role) : HubCallerContext
    {
        private readonly ClaimsPrincipal _user = new(new ClaimsIdentity(
            new[]
            {
                new Claim(ClaimTypes.NameIdentifier, userId.ToString()),
                new Claim(ClaimTypes.Role, role)
            },
            "TestAuth"));

        public override string ConnectionId => "conn-1";
        public override string? UserIdentifier => userId.ToString();
        public override ClaimsPrincipal? User => _user;
        public override IDictionary<object, object?> Items { get; } = new Dictionary<object, object?>();
        public override Microsoft.AspNetCore.Http.Features.IFeatureCollection Features { get; } = new Microsoft.AspNetCore.Http.Features.FeatureCollection();
        public override CancellationToken ConnectionAborted => CancellationToken.None;
        public override void Abort() { }
    }
}
