using System.Text;
using FluentValidation;
using Identity.Application;
using Identity.Contracts.Auth;
using Identity.Contracts.Invitations;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TournamentCreator.WebApi.Services;
using Tournaments.Application;
using Tournaments.Application.Features.Players.GetPlayerMatches;
using Tournaments.Application.Features.Players.GetPlayerStats;
using Tournaments.Application.Features.Players.GetPlayerTitles;
using Tournaments.Application.Features.Players.Services;
using Tournaments.Application.Features.Tournaments.GetTournamentById;
using Tournaments.Contracts.Matches;
using Tournaments.Contracts.Players;
using Tournaments.Contracts.Tournaments;
using Tournaments.Domain.Entities;
using Tournaments.Domain.Enums;
using Tournaments.Domain.Repositories;
using Tournaments.Domain.ValueObjects;
using Tournaments.Infrastructure.Persistence;
using Tournaments.Infrastructure.Repositories;
using Xunit;

namespace Tournaments.UnitTests;

public class Wave2PerformanceAndContractTests
{
    [Fact]
    public async Task PlayerHandlers_ShouldUseFilteredQueries_NeverCallingGetAllAsync()
    {
        var tournamentRepo = new SpyTournamentRepository();
        var draftRepo = new SpyDraftSessionRepository();
        var matchRepo = new SpyMatchSeriesRepository();
        var resolver = new PlayerParticipationResolver();
        var aggregator = new PlayerStatsAggregator();

        var tournament = new Tournament(
            "Filtered Cup",
            TournamentFormatConfig.Create(TournamentType.DirectPlayoffs, PlayoffFormat.SingleElimination, 4).Value!,
            SeriesConfig.Create(SeriesFormat.Bo1, SeriesFormat.Bo3, SeriesFormat.Bo3).Value!);
        var playerId = Guid.NewGuid();
        var draft = new DraftSession(tournament.Id, 4);
        draft.AddPlayerToPool(playerId, "FilteredPlayer", "76561198012345678");
        draft.SelectCaptain(playerId, draft.DraftVersion);

        tournamentRepo.Items.Add(tournament);
        draftRepo.Items.Add(draft);

        var profile = new PlayerProfileSummaryDto("FilteredPlayer", null, null, "76561198012345678", null, null, null, null, Array.Empty<string>(), null);

        var statsHandler = new GetPlayerStatsHandler(tournamentRepo, draftRepo, matchRepo, resolver, aggregator);
        var stats = await statsHandler.Handle(new GetPlayerStatsQuery(playerId, profile), CancellationToken.None);
        Assert.Single(stats.AvailableTournaments);

        var matchesHandler = new GetPlayerMatchesHandler(tournamentRepo, draftRepo, matchRepo, resolver);
        var matches = await matchesHandler.Handle(new GetPlayerMatchesQuery(playerId, "76561198012345678"), CancellationToken.None);
        Assert.Equal(0, matches.TotalCount);

        var titlesHandler = new GetPlayerTitlesHandler(tournamentRepo, draftRepo, matchRepo, resolver);
        var titles = await titlesHandler.Handle(new GetPlayerTitlesQuery(playerId, "76561198012345678"), CancellationToken.None);
        Assert.Single(titles.TournamentsHistory);

        Assert.Equal(0, tournamentRepo.GetAllCalls);
        Assert.Equal(0, draftRepo.GetAllCalls);
        Assert.Equal(0, matchRepo.GetAllCalls);
        Assert.Equal(3, draftRepo.GetByPlayerCalls);
        Assert.Equal(3, tournamentRepo.GetByIdsCalls);
        Assert.Equal(3, matchRepo.GetByTournamentIdsCalls);
    }

    [Fact]
    public async Task PlayerHandlers_WhenNoDraftSessionsFound_ShouldShortCircuitWithoutLoadingTournamentsOrMatches()
    {
        var tournamentRepo = new SpyTournamentRepository();
        var draftRepo = new SpyDraftSessionRepository();
        var matchRepo = new SpyMatchSeriesRepository();
        var resolver = new PlayerParticipationResolver();
        var aggregator = new PlayerStatsAggregator();

        var playerId = Guid.NewGuid();
        var profile = new PlayerProfileSummaryDto("NewPlayer", null, null, null, null, null, null, null, Array.Empty<string>(), null);

        await new GetPlayerStatsHandler(tournamentRepo, draftRepo, matchRepo, resolver, aggregator)
            .Handle(new GetPlayerStatsQuery(playerId, profile), CancellationToken.None);
        await new GetPlayerMatchesHandler(tournamentRepo, draftRepo, matchRepo, resolver)
            .Handle(new GetPlayerMatchesQuery(playerId, null), CancellationToken.None);
        await new GetPlayerTitlesHandler(tournamentRepo, draftRepo, matchRepo, resolver)
            .Handle(new GetPlayerTitlesQuery(playerId, null), CancellationToken.None);

        Assert.Equal(3, draftRepo.GetByPlayerCalls);
        Assert.Equal(0, tournamentRepo.GetByIdsCalls);
        Assert.Equal(0, matchRepo.GetByTournamentIdsCalls);
    }

    [Fact]
    public async Task MediatR_WhenBothModulesRegistered_ShouldRunValidationBehaviorOnlyOnce()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddTournamentsApplication();
        services.AddIdentityApplication();

        var countingValidator = new CountingSampleValidator();
        services.AddSingleton<IValidator<SampleValidatedRequest>>(countingValidator);
        services.AddTransient<IRequestHandler<SampleValidatedRequest, string>, SampleValidatedRequestHandler>();

        await using var provider = services.BuildServiceProvider();
        var sender = provider.GetRequiredService<ISender>();

        var result = await sender.Send(new SampleValidatedRequest("ok"));
        Assert.Equal("ok", result);
        Assert.Equal(1, countingValidator.ValidateCalls);
    }

    [Fact]
    public void CleanedDtos_ShouldNotExposeRemovedDeadProperties_AndUploadMatchReplayResultIsInContracts()
    {
        Assert.Null(typeof(CurrentUserProfileDto).GetProperty("CreatedAtUtc"));
        Assert.Null(typeof(CurrentUserProfileDto).GetProperty("LastLoginAtUtc"));
        Assert.Null(typeof(CurrentUserProfileDto).GetProperty("PreferredLandingPage"));

        Assert.Null(typeof(ValidateInvitationDto).GetProperty("Email"));

        var standingsProps = typeof(TournamentStandingsDto).GetProperties().Select(p => p.Name).ToList();
        Assert.Equal(["Standings"], standingsProps);

        Assert.Equal("Tournaments.Contracts.Matches", typeof(UploadMatchReplayResult).Namespace);
    }

    [Fact]
    public async Task GetTournamentByIdHandler_ShouldIncludeDraftPlayerPoolOnlyDuringRegistrationOrDrafting()
    {
        var tourneyRepo = new InMemoryTournamentRepository();
        var draftRepo = new InMemoryDraftSessionRepository();

        var tournament = new Tournament(
            "Pool Visibility Cup",
            TournamentFormatConfig.Create(TournamentType.DirectPlayoffs, PlayoffFormat.SingleElimination, 4).Value!,
            SeriesConfig.Create(SeriesFormat.Bo1, SeriesFormat.Bo3, SeriesFormat.Bo3).Value!);
        var draft = new DraftSession(tournament.Id, 4);
        var pid = Guid.NewGuid();
        draft.AddPlayerToPool(pid, "PoolPlayer", "76561198012345678");
        tournament.AssignDraftSession(draft.Id);
        tournament.OpenRegistrations();

        await tourneyRepo.AddAsync(tournament);
        await draftRepo.AddAsync(draft);

        var handler = new GetTournamentByIdHandler(tourneyRepo, draftRepo);

        // 1. RegistrationOpen -> expõe DraftPlayerPool
        var regOpenDto = await handler.Handle(new GetTournamentByIdQuery(tournament.Id), CancellationToken.None);
        Assert.NotNull(regOpenDto?.DraftPlayerPool);
        Assert.Single(regOpenDto!.DraftPlayerPool!);

        // 2. InProgress -> omite DraftPlayerPool (null), mantendo RegisteredPlayerCount
        tournament.AddTeam(Guid.NewGuid(), "T1");
        tournament.AddTeam(Guid.NewGuid(), "T2");
        tournament.AddTeam(Guid.NewGuid(), "T3");
        tournament.AddTeam(Guid.NewGuid(), "T4");
        tournament.Start();
        await tourneyRepo.UpdateAsync(tournament);

        var inProgressDto = await handler.Handle(new GetTournamentByIdQuery(tournament.Id), CancellationToken.None);
        Assert.Null(inProgressDto?.DraftPlayerPool);
        Assert.Equal(1, inProgressDto?.RegisteredPlayerCount);
    }

    [Fact]
    public async Task TournamentWebhookStreamService_ShouldSerializeSseEventsInCamelCase()
    {
        var streamService = new TournamentWebhookStreamService();
        using var cts = new CancellationTokenSource();

        var httpCtx = new DefaultHttpContext();
        var bodyStream = new MemoryStream();
        httpCtx.Response.Body = bodyStream;

        var streamTask = streamService.StreamToResponseAsync(httpCtx.Response, null, cts.Token, "user-1");

        var evt = new TournamentWebhookEventDto(
            Guid.NewGuid(),
            "Camel Cup",
            "TournamentStarted",
            "Started!",
            2,
            "InProgress",
            null,
            null,
            null,
            DateTime.UtcNow);
        streamService.Publish(evt);

        await Task.Delay(50);
        await cts.CancelAsync();
        await streamTask;

        bodyStream.Position = 0;
        var payload = await new StreamReader(bodyStream, Encoding.UTF8).ReadToEndAsync();
        Assert.Contains("\"tournamentId\":", payload);
        Assert.Contains("\"eventType\":\"TournamentStarted\"", payload);
        Assert.DoesNotContain("\"TournamentId\":", payload);
    }

    [Fact]
    public void MatchGameConfiguration_ShouldConfigureValueComparerOnBanHeroLists()
    {
        var options = new DbContextOptionsBuilder<TournamentDbContext>()
            .UseNpgsql("Host=localhost;Database=TournamentEngineTest;Username=postgres;Password=postgres")
            .Options;

        using var ctx = new TournamentDbContext(options);
        var entityType = ctx.Model.FindEntityType(typeof(MatchGame));
        Assert.NotNull(entityType);

        var teamABans = entityType!.FindProperty(nameof(MatchGame.TeamABanHeroIds));
        var teamBBans = entityType.FindProperty(nameof(MatchGame.TeamBBanHeroIds));
        Assert.NotNull(teamABans?.GetValueComparer());
        Assert.NotNull(teamBBans?.GetValueComparer());
    }

    #region Helpers

    public record SampleValidatedRequest(string Value) : IRequest<string>;

    private sealed class SampleValidatedRequestHandler : IRequestHandler<SampleValidatedRequest, string>
    {
        public Task<string> Handle(SampleValidatedRequest request, CancellationToken cancellationToken) =>
            Task.FromResult(request.Value);
    }

    private sealed class CountingSampleValidator : AbstractValidator<SampleValidatedRequest>
    {
        public int ValidateCalls { get; private set; }

        public override Task<FluentValidation.Results.ValidationResult> ValidateAsync(
            ValidationContext<SampleValidatedRequest> context,
            CancellationToken cancellation = default)
        {
            ValidateCalls++;
            return base.ValidateAsync(context, cancellation);
        }
    }

    private sealed class SpyTournamentRepository : ITournamentRepository
    {
        public List<Tournament> Items { get; } = [];
        public int GetAllCalls { get; private set; }
        public int GetByIdsCalls { get; private set; }

        public Task<Tournament?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult(Items.FirstOrDefault(t => t.Id == id));

        public Task<IReadOnlyList<Tournament>> GetAllAsync(CancellationToken cancellationToken = default)
        {
            GetAllCalls++;
            return Task.FromResult<IReadOnlyList<Tournament>>(Items.ToList());
        }

        public Task<IReadOnlyList<Tournament>> GetByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken = default)
        {
            GetByIdsCalls++;
            var set = ids.ToHashSet();
            return Task.FromResult<IReadOnlyList<Tournament>>(Items.Where(t => set.Contains(t.Id)).ToList());
        }

        public Task AddAsync(Tournament tournament, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task UpdateAsync(Tournament tournament, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task DeleteAsync(Tournament tournament, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class SpyDraftSessionRepository : IDraftSessionRepository
    {
        public List<DraftSession> Items { get; } = [];
        public int GetAllCalls { get; private set; }
        public int GetByPlayerCalls { get; private set; }

        public Task<DraftSession?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult(Items.FirstOrDefault(s => s.Id == id));

        public Task<DraftSession?> GetByTournamentIdAsync(Guid tournamentId, CancellationToken cancellationToken = default) =>
            Task.FromResult(Items.FirstOrDefault(s => s.TournamentId == tournamentId));

        public Task<IReadOnlyList<DraftSession>> GetAllAsync(CancellationToken cancellationToken = default)
        {
            GetAllCalls++;
            return Task.FromResult<IReadOnlyList<DraftSession>>(Items.ToList());
        }

        public Task<IReadOnlyList<DraftSession>> GetByPlayerAsync(Guid playerId, IReadOnlyCollection<string>? externalUserIds = null, CancellationToken cancellationToken = default)
        {
            GetByPlayerCalls++;
            return Task.FromResult<IReadOnlyList<DraftSession>>(Items.ToList());
        }

        public Task AddAsync(DraftSession session, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task UpdateAsync(DraftSession session, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task DeleteAsync(DraftSession session, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class SpyMatchSeriesRepository : IMatchSeriesRepository
    {
        public List<MatchSeries> Items { get; } = [];
        public int GetAllCalls { get; private set; }
        public int GetByTournamentIdsCalls { get; private set; }

        public Task<MatchSeries?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult(Items.FirstOrDefault(m => m.Id == id));

        public Task<IReadOnlyList<MatchSeries>> GetByTournamentIdAsync(Guid tournamentId, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<MatchSeries>>(Items.Where(m => m.TournamentId == tournamentId).ToList());

        public Task<IReadOnlyList<MatchSeries>> GetAllAsync(CancellationToken cancellationToken = default)
        {
            GetAllCalls++;
            return Task.FromResult<IReadOnlyList<MatchSeries>>(Items.ToList());
        }

        public Task<IReadOnlyList<MatchSeries>> GetByTournamentIdsAsync(IReadOnlyCollection<Guid> tournamentIds, CancellationToken cancellationToken = default)
        {
            GetByTournamentIdsCalls++;
            var set = tournamentIds.ToHashSet();
            return Task.FromResult<IReadOnlyList<MatchSeries>>(Items.Where(m => set.Contains(m.TournamentId)).ToList());
        }

        public Task AddAsync(MatchSeries series, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task AddRangeAsync(IEnumerable<MatchSeries> seriesList, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task UpdateAsync(MatchSeries series, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task RemoveRangeAsync(IEnumerable<MatchSeries> seriesList, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    #endregion
}
