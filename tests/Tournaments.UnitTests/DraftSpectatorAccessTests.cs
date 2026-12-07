using System.Security.Claims;
using BuildingBlocks.Domain;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Connections.Features;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using TournamentCreator.WebApi.Controllers.v1;
using TournamentCreator.WebApi.Hubs.v1;
using Tournaments.Application.Features.Draft;
using Tournaments.Application.Features.Draft.GetDraftSnapshot;
using Tournaments.Contracts.Draft;
using Tournaments.Domain.Entities;
using Tournaments.Domain.Enums;
using Tournaments.Domain.Repositories;

namespace Tournaments.UnitTests;

public class DraftSpectatorAccessTests
{
    [Fact]
    public async Task GetDraftSnapshot_WhenDraftInProgress_AndNonAdminSpectator_ShouldReturnSnapshot()
    {
        var draft = BuildReadyToCompleteDraftSession(Guid.NewGuid(), teamCount: 4);
        var repo = new InMemoryDraftSessionRepository(draft);
        var handler = new GetDraftSnapshotHandler(repo);

        var snapshot = await handler.Handle(new GetDraftSnapshotQuery(draft.Id, IsAdmin: false), CancellationToken.None);

        Assert.Equal(draft.Id, snapshot.DraftSessionId);
        Assert.NotEqual(nameof(DraftState.Completed), snapshot.State);
    }

    [Fact]
    public async Task GetDraftSnapshot_WhenDraftCompleted_AndNonAdmin_ShouldThrowForbiddenDomainException()
    {
        var draft = BuildCompletedDraftSession(Guid.NewGuid(), teamCount: 4);
        var repo = new InMemoryDraftSessionRepository(draft);
        var handler = new GetDraftSnapshotHandler(repo);

        var ex = await Assert.ThrowsAsync<ForbiddenDomainException>(
            () => handler.Handle(new GetDraftSnapshotQuery(draft.Id, IsAdmin: false), CancellationToken.None));

        Assert.Contains("concluído", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task GetDraftSnapshot_WhenDraftCompleted_AndAdmin_ShouldReturnSnapshot()
    {
        var draft = BuildCompletedDraftSession(Guid.NewGuid(), teamCount: 4);
        var repo = new InMemoryDraftSessionRepository(draft);
        var handler = new GetDraftSnapshotHandler(repo);

        var snapshot = await handler.Handle(new GetDraftSnapshotQuery(draft.Id, IsAdmin: true), CancellationToken.None);

        Assert.Equal(draft.Id, snapshot.DraftSessionId);
        Assert.Equal(nameof(DraftState.Completed), snapshot.State);
    }

    [Theory]
    [InlineData("Player", false)]
    [InlineData("User", false)]
    [InlineData("TournamentAdmin", true)]
    [InlineData("SuperAdmin", true)]
    public async Task DraftController_GetSnapshot_ShouldForwardIsAdminBasedOnRole(string role, bool expectedIsAdmin)
    {
        var sender = new RecordingSender();
        var controller = new DraftController(sender)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(
                    [
                        new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()),
                        new Claim(ClaimTypes.Role, role)
                    ], "TestAuth"))
                }
            }
        };

        var draftSessionId = Guid.NewGuid();
        var result = await controller.GetSnapshot(draftSessionId, CancellationToken.None);

        Assert.IsType<OkObjectResult>(result.Result);
        Assert.NotNull(sender.LastQuery);
        Assert.Equal(draftSessionId, sender.LastQuery!.DraftSessionId);
        Assert.Equal(expectedIsAdmin, sender.LastQuery.IsAdmin);
    }

    [Fact]
    public async Task TournamentDraftHub_JoinTournamentDraft_WhenInProgress_AndNonParticipant_ShouldAllowSpectator()
    {
        var tournamentId = Guid.NewGuid();
        var draft = BuildReadyToCompleteDraftSession(tournamentId, teamCount: 4);
        var (hub, groups) = CreateHubWithDraft(draft, role: "User");

        await hub.JoinTournamentDraft(tournamentId);

        Assert.Contains(groups.AddedGroups, g => g.GroupName == TournamentDraftHub.GetGroupName(tournamentId));
    }

    [Fact]
    public async Task TournamentDraftHub_JoinTournamentDraft_WhenCompleted_AndNonAdmin_ShouldThrowHubException()
    {
        var tournamentId = Guid.NewGuid();
        var draft = BuildCompletedDraftSession(tournamentId, teamCount: 4);
        var (hub, groups) = CreateHubWithDraft(draft, role: "User");

        var ex = await Assert.ThrowsAsync<HubException>(() => hub.JoinTournamentDraft(tournamentId));

        Assert.Contains("concluído", ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(groups.AddedGroups);
    }

    [Theory]
    [InlineData("TournamentAdmin")]
    [InlineData("SuperAdmin")]
    public async Task TournamentDraftHub_JoinTournamentDraft_WhenCompleted_AndAdmin_ShouldAllow(string adminRole)
    {
        var tournamentId = Guid.NewGuid();
        var draft = BuildCompletedDraftSession(tournamentId, teamCount: 4);
        var (hub, groups) = CreateHubWithDraft(draft, role: adminRole);

        await hub.JoinTournamentDraft(tournamentId);

        Assert.Contains(groups.AddedGroups, g => g.GroupName == TournamentDraftHub.GetGroupName(tournamentId));
    }

    private static (TournamentDraftHub Hub, RecordingGroupManager Groups) CreateHubWithDraft(DraftSession draft, string role)
    {
        var services = new ServiceCollection();
        services.AddScoped<IDraftSessionRepository>(_ => new InMemoryDraftSessionRepository(draft));
        var provider = services.BuildServiceProvider();

        var httpContext = new DefaultHttpContext { RequestServices = provider };
        httpContext.Features.Set<IHttpContextFeature>(new StubHttpContextFeature { HttpContext = httpContext });

        var principal = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()),
            new Claim(ClaimTypes.Role, role)
        ], "TestAuth"));

        var groups = new RecordingGroupManager();
        var hub = new TournamentDraftHub(NullLogger<TournamentDraftHub>.Instance)
        {
            Context = new StubHubCallerContext(principal, httpContext),
            Groups = groups
        };

        return (hub, groups);
    }

    private static DraftSession BuildReadyToCompleteDraftSession(Guid tournamentId, int teamCount)
    {
        var draft = new DraftSession(tournamentId, teamCount);
        int startersNeeded = teamCount * 5;

        var poolPlayers = new List<Guid>();
        for (int i = 0; i < startersNeeded; i++)
        {
            var id = Guid.NewGuid();
            poolPlayers.Add(id);
            draft.AddPlayerToPool(id, $"Player {i + 1}");
        }

        var teams = draft.Teams.ToList();
        for (int i = 0; i < teamCount; i++)
        {
            draft.SelectCaptain(poolPlayers[i], draft.DraftVersion, teams[i].Id);
        }

        draft.AdvanceToCaptainOrderSelection(draft.DraftVersion);
        draft.FinalizeCaptainOrder(PickOrderType.Manual, teams.Select(t => t.Id).ToList(), draft.DraftVersion);

        for (int i = teamCount; i < startersNeeded; i++)
        {
            draft.PickStarterPlayer(poolPlayers[i], draft.DraftVersion);
        }

        return draft;
    }

    private static DraftSession BuildCompletedDraftSession(Guid tournamentId, int teamCount)
    {
        var draft = BuildReadyToCompleteDraftSession(tournamentId, teamCount);
        draft.CompleteDraft(draft.DraftVersion);
        return draft;
    }

    private sealed class InMemoryDraftSessionRepository(DraftSession session) : IDraftSessionRepository
    {
        public Task<DraftSession?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult(session.Id == id ? session : null);

        public Task<DraftSession?> GetByTournamentIdAsync(Guid tournamentId, CancellationToken cancellationToken = default) =>
            Task.FromResult(session.TournamentId == tournamentId ? session : null);

        public Task<IReadOnlyList<DraftSession>> GetAllAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<DraftSession>>([session]);

        public Task AddAsync(DraftSession s, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task UpdateAsync(DraftSession s, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task DeleteAsync(DraftSession s, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class RecordingSender : ISender
    {
        public GetDraftSnapshotQuery? LastQuery { get; private set; }

        public Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellationToken = default)
        {
            if (request is GetDraftSnapshotQuery query)
            {
                LastQuery = query;
                var dto = DraftSnapshotMapper.ToSnapshotDto(new DraftSession(Guid.NewGuid(), 4));
                return Task.FromResult((TResponse)(object)dto);
            }

            throw new NotSupportedException();
        }

        public Task Send<TRequest>(TRequest request, CancellationToken cancellationToken = default) where TRequest : IRequest =>
            throw new NotSupportedException();

        public Task<object?> Send(object request, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public IAsyncEnumerable<TResponse> CreateStream<TResponse>(IStreamRequest<TResponse> request, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public IAsyncEnumerable<object?> CreateStream(object request, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private sealed class RecordingGroupManager : IGroupManager
    {
        public List<(string ConnectionId, string GroupName)> AddedGroups { get; } = [];

        public Task AddToGroupAsync(string connectionId, string groupName, CancellationToken cancellationToken = default)
        {
            AddedGroups.Add((connectionId, groupName));
            return Task.CompletedTask;
        }

        public Task RemoveFromGroupAsync(string connectionId, string groupName, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }

    private sealed class StubHttpContextFeature : IHttpContextFeature
    {
        public HttpContext? HttpContext { get; set; }
    }

    private sealed class StubHubCallerContext(ClaimsPrincipal user, HttpContext httpContext) : HubCallerContext
    {
        public override string ConnectionId { get; } = Guid.NewGuid().ToString("N");
        public override string? UserIdentifier => user.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        public override ClaimsPrincipal? User => user;
        public override IDictionary<object, object?> Items { get; } = new Dictionary<object, object?>();
        public override IFeatureCollection Features => httpContext.Features;
        public override CancellationToken ConnectionAborted => CancellationToken.None;
        public override void Abort() { }
    }
}
