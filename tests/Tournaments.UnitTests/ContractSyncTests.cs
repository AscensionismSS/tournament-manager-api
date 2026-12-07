using Identity.Application.Features.Auth;
using Identity.Contracts.Auth;
using Identity.Domain.Entities;
using Identity.Domain.Enums;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging.Abstractions;
using TournamentCreator.WebApi.Hubs.v1;
using TournamentCreator.WebApi.Services;
using Tournaments.Application.Features.Draft.CancelSubstitution;
using Tournaments.Application.Features.Draft.CompleteDraft;
using Tournaments.Application.Features.Draft.StartSubstitution;
using Tournaments.Contracts.Draft;
using Tournaments.Domain.Entities;
using Tournaments.Domain.Enums;
using Tournaments.Domain.ValueObjects;
using Tournaments.Infrastructure.Repositories;

namespace Tournaments.UnitTests;

public class ContractSyncTests
{
    [Fact]
    public void UserMapper_SteamId_ShouldSerializeAsStringWithoutPrecisionLoss_AndIsSteamLinkedValidatesProperly()
    {
        const ulong preciseSteamId = 76561198012345679ul; // Acima de 2^53 (9007199254740992)
        var user = new User("sync@dota.local", "hash", "SyncPlayer", UserRole.User);
        user.LinkSteamAccount(preciseSteamId, "SyncPlayer");

        var profileDto = user.ToCurrentUserProfileDto();
        var statusDto = user.ToSteamLinkStatusDto();

        Assert.Equal("76561198012345679", profileDto.SteamId);
        Assert.Equal("76561198012345679", statusDto.SteamId);
        Assert.True(profileDto.IsSteamLinked);
        Assert.True(statusDto.IsSteamLinked);

        var unlinkedNull = new SteamLinkStatusDto(Guid.NewGuid(), null, false, null, null, null, null);
        var unlinkedEmpty = new SteamLinkStatusDto(Guid.NewGuid(), " ", false, null, null, null, null);
        var unlinkedZero = new SteamLinkStatusDto(Guid.NewGuid(), "0", false, null, null, null, null);

        Assert.False(unlinkedNull.IsSteamLinked);
        Assert.False(unlinkedEmpty.IsSteamLinked);
        Assert.False(unlinkedZero.IsSteamLinked);
    }

    [Fact]
    public async Task StartAndCancelSubstitutionHandlers_ShouldEmitBothSpecificEventAndDraftStateSnapshot()
    {
        var session = BuildCompletedDraftSession(Guid.NewGuid(), teamCount: 4);
        var draftRepo = new InMemoryDraftSessionRepository();
        await draftRepo.AddAsync(session);

        var targetTeam = session.Teams.First();
        var targetStarter = targetTeam.Starters.First(p => p.Id != targetTeam.CaptainId);

        var notifier = new TestRealtimeNotifier();
        var startHandler = new StartSubstitutionHandler(draftRepo, notifier);
        var cancelHandler = new CancelSubstitutionHandler(draftRepo, notifier);

        var afterStart = await startHandler.Handle(
            new StartSubstitutionCommand(session.Id, targetStarter.Id, targetTeam.Id, session.DraftVersion),
            CancellationToken.None);

        Assert.Contains($"SubstitutionStarted_{targetStarter.Id}", notifier.Notifications);
        Assert.Contains($"Snapshot_v{afterStart.DraftVersion}", notifier.Notifications);

        notifier.Notifications.Clear();

        var afterCancel = await cancelHandler.Handle(
            new CancelSubstitutionCommand(session.Id, afterStart.DraftVersion),
            CancellationToken.None);

        Assert.Contains("SubstitutionCanceled", notifier.Notifications);
        Assert.Contains($"Snapshot_v{afterCancel.DraftVersion}", notifier.Notifications);
    }

    [Fact]
    public async Task UserRealtimeNotifier_NotifySteamUnlockedAsync_ShouldSendOnlyToUserGroup_NotClientsUser()
    {
        var userId = Guid.NewGuid();
        var hubContext = new RecordingHubContext();
        var notifier = new UserRealtimeNotifier(hubContext, NullLogger<UserRealtimeNotifier>.Instance);
        var evt = new SteamUnlockedEventDto(userId, false, false, DateTime.UtcNow);

        await notifier.NotifySteamUnlockedAsync(userId, evt);

        Assert.Single(hubContext.RecordingClients.GroupCalls);
        Assert.Equal($"user-{userId}", hubContext.RecordingClients.GroupCalls[0]);
        Assert.Empty(hubContext.RecordingClients.UserCalls);
        Assert.Single(hubContext.RecordingClients.ClientProxy.SteamUnlockedEvents);
    }

    [Fact]
    public async Task CompleteDraftHandler_And_TournamentRealtimeNotifier_ShouldPropagateTournamentNameInSseDraftCompleted()
    {
        var tournament = new Tournament(
            "Copa Sync 2026",
            TournamentFormatConfig.Create(TournamentType.DirectPlayoffs, PlayoffFormat.SingleElimination, 4).Value,
            SeriesConfig.Create(null, SeriesFormat.Bo3, SeriesFormat.Bo3).Value);

        var tournamentRepo = new InMemoryTournamentRepository();
        await tournamentRepo.AddAsync(tournament);

        var session = BuildReadyToCompleteDraftSession(tournament.Id, teamCount: 4);
        var draftRepo = new InMemoryDraftSessionRepository();
        await draftRepo.AddAsync(session);

        var hubContext = new RecordingHubContext();
        var webhookStream = new TournamentWebhookStreamService();
        var (_, reader) = webhookStream.Subscribe(tournament.Id);
        var notifier = new TournamentRealtimeNotifier(
            hubContext,
            webhookStream,
            NullLogger<TournamentRealtimeNotifier>.Instance);

        var handler = new CompleteDraftHandler(draftRepo, tournamentRepo, notifier);
        await handler.Handle(new CompleteDraftCommand(session.Id, session.DraftVersion), CancellationToken.None);

        Assert.True(reader.TryRead(out var sseEvent));
        Assert.NotNull(sseEvent);
        Assert.Equal("DraftCompleted", sseEvent.EventType);
        Assert.Equal("Copa Sync 2026", sseEvent.TournamentName);
    }

    private static DraftSession BuildReadyToCompleteDraftSession(Guid tournamentId, int teamCount)
    {
        var draft = new DraftSession(tournamentId, teamCount);
        int startersNeeded = teamCount * 5;
        var poolPlayers = new List<DraftPlayer>();
        for (int i = 0; i < startersNeeded + 1; i++)
        {
            var id = Guid.NewGuid();
            var name = $"Player_{i}";
            poolPlayers.Add(new DraftPlayer(id, name));
            draft.AddPlayerToPool(id, name);
        }

        var teams = draft.Teams.ToList();
        for (int i = 0; i < teamCount; i++)
        {
            draft.SelectCaptain(poolPlayers[i].Id, draft.DraftVersion, teams[i].Id);
        }

        draft.AdvanceToCaptainOrderSelection(draft.DraftVersion);
        draft.FinalizeCaptainOrder(PickOrderType.Manual, teams.Select(t => t.Id).ToList(), draft.DraftVersion);

        for (int i = teamCount; i < startersNeeded; i++)
        {
            draft.PickStarterPlayer(poolPlayers[i].Id, draft.DraftVersion);
        }

        return draft;
    }

    private static DraftSession BuildCompletedDraftSession(Guid tournamentId, int teamCount)
    {
        var draft = BuildReadyToCompleteDraftSession(tournamentId, teamCount);
        draft.CompleteDraft(draft.DraftVersion);
        return draft;
    }

    private sealed class RecordingHubContext : IHubContext<TournamentDraftHub, ITournamentDraftClient>
    {
        public RecordingHubClients RecordingClients { get; } = new();
        public IHubClients<ITournamentDraftClient> Clients => RecordingClients;
        public IGroupManager Groups => throw new NotImplementedException();
    }

    private sealed class RecordingHubClients : IHubClients<ITournamentDraftClient>
    {
        public RecordingDraftClient ClientProxy { get; } = new();
        public List<string> GroupCalls { get; } = [];
        public List<string> UserCalls { get; } = [];

        public ITournamentDraftClient All => ClientProxy;
        public ITournamentDraftClient AllExcept(IReadOnlyList<string> excludedConnectionIds) => ClientProxy;
        public ITournamentDraftClient Client(string connectionId) => ClientProxy;
        public ITournamentDraftClient Clients(IReadOnlyList<string> connectionIds) => ClientProxy;
        public ITournamentDraftClient Group(string groupName)
        {
            GroupCalls.Add(groupName);
            return ClientProxy;
        }
        public ITournamentDraftClient GroupExcept(string groupName, IReadOnlyList<string> excludedConnectionIds) => ClientProxy;
        public ITournamentDraftClient Groups(IReadOnlyList<string> groupNames) => ClientProxy;
        public ITournamentDraftClient User(string userId)
        {
            UserCalls.Add(userId);
            return ClientProxy;
        }
        public ITournamentDraftClient Users(IReadOnlyList<string> userIds) => ClientProxy;
    }

    private sealed class RecordingDraftClient : ITournamentDraftClient
    {
        public List<SteamUnlockedEventDto> SteamUnlockedEvents { get; } = [];

        public Task ReceiveDraftStateSnapshot(DraftStateSnapshotDto snapshot) => Task.CompletedTask;
        public Task ReceiveSubstitutionStarted(SubstitutionStartedEventDto evt) => Task.CompletedTask;
        public Task ReceiveSubstitutionCanceled(SubstitutionCanceledEventDto evt) => Task.CompletedTask;
        public Task ReceiveDraftCompleted(DraftCompletedEventDto evt) => Task.CompletedTask;
        public Task ReceiveSecuritySettingsChanged(Tournaments.Contracts.Security.PublicSecurityStatusDto settings) => Task.CompletedTask;
        public Task ReceiveSteamUnlocked(SteamUnlockedEventDto evt)
        {
            SteamUnlockedEvents.Add(evt);
            return Task.CompletedTask;
        }
    }
}
