using System.Reflection;
using Identity.Application.Features.Auth.RegisterWithInvitation;
using Identity.Application.Features.Members.GetMemberByDisplayName;
using Identity.Application.Features.Members.GetMemberById;
using Identity.Contracts.Members;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TournamentCreator.WebApi.Controllers.v1;
using TournamentCreator.WebApi.Hubs.v1;
using Tournaments.Application.Features.Matches.GetMatchById;
using Tournaments.Application.Features.Players.GetPlayerMatches;
using Tournaments.Application.Features.Players.GetPlayerStats;
using Tournaments.Application.Features.Players.GetPlayerTitles;
using Tournaments.Application.Features.Players.Services;
using Tournaments.Contracts.Players;
using Tournaments.Domain.Entities;
using Tournaments.Domain.Enums;
using Tournaments.Domain.Repositories;
using Tournaments.Domain.ValueObjects;
using Xunit;

namespace Tournaments.UnitTests;

public class PlayerStatsTests
{
    private static PlayerProfileSummaryDto CreateProfile(string name = "Miracle-") => new(
        name,
        name,
        "https://avatar.url/p.jpg",
        "76561198052079950",
        "https://steamcommunity.com/profiles/76561198052079950",
        "91814222",
        80,
        15,
        new[] { "Carry", "Mid" },
        "Mid");

    [Fact]
    public async Task GetPlayerStatsAndTitlesAndMatches_ShouldComputeCompleteMetricsAndHideWalkoversByDefault()
    {
        var playerId = Guid.NewGuid();
        var teammateId = Guid.NewGuid();
        var opponentId = Guid.NewGuid();

        var tournament = new Tournament(
            "Copa Tsuru #1",
            TournamentFormatConfig.Create(TournamentType.DirectPlayoffs, PlayoffFormat.SingleElimination, 4, 1).Value,
            SeriesConfig.Create(null, SeriesFormat.Bo3, SeriesFormat.Bo3).Value,
            bannerUrl: "/uploads/banners/copa1.png");
        var teamAId = Guid.NewGuid();
        var teamBId = Guid.NewGuid();
        tournament.AddTeam(teamAId, "Team Radiant");
        tournament.AddTeam(teamBId, "Team Dire");
        tournament.AddTeam(Guid.NewGuid(), "Team Three");
        tournament.AddTeam(Guid.NewGuid(), "Team Four");
        tournament.Start();
        tournament.CrownChampion(teamAId, "Team Radiant");
        tournament.Complete();

        var draft = new DraftSession(tournament.Id, 4);
        draft.AddPlayerToPool(playerId, "Miracle-", "76561198052079950");
        draft.AddPlayerToPool(teammateId, "Gh", "76561198000000002");
        draft.AddPlayerToPool(opponentId, "Puppey", "76561198000000003");
        // Adiciona times diretamente via reflexão ou métodos públicos de draft
        var teamA = new DraftTeam(playerId, "Miracle-", "76561198052079950");
        typeof(DraftTeam).GetProperty("Id")!.SetValue(teamA, teamAId);
        teamA.Rename("Team Radiant");

        var teamB = new DraftTeam(opponentId, "Puppey", "76561198000000003");
        typeof(DraftTeam).GetProperty("Id")!.SetValue(teamB, teamBId);
        teamB.Rename("Team Dire");

        var teamsField = typeof(DraftSession).GetField("_teams", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var teamsList = (List<DraftTeam>)teamsField.GetValue(draft)!;
        teamsList.Add(teamA);
        teamsList.Add(teamB);

        var series = new MatchSeries(tournament.Id, "GF", SeriesFormat.Bo3, round: 2);
        series.AssignTeams(teamAId, "Team Radiant", teamBId, "Team Dire");

        // Jogo 1: Replay - Vitória do Time A
        series.RecordGameReplay(
            winnerTeamId: teamAId,
            durationSeconds: 2400,
            teamAKills: 30,
            teamBKills: 15,
            dotaMatchId: 9001,
            playerStats: new[]
            {
                new PlayerGameStats(
                    playerId, teamAId, 74, 12, 2, 14, 28000, 720, 810, new[] { 1, 2 },
                    "Miracle-", "Miracle-", "Invoker", new[] { "Blink", "BKB" },
                    WardsPlaced: 4, WardsDestroyed: 2, TowerDamage: 6500, HeroDamage: 38000, HeroHealing: 500),
                new PlayerGameStats(
                    opponentId, teamBId, 86, 3, 8, 9, 12000, 310, 390, new[] { 3 },
                    "Puppey", "Puppey", "Rubick", new[] { "Aether" },
                    WardsPlaced: 14, WardsDestroyed: 6, TowerDamage: 400, HeroDamage: 11000, HeroHealing: 2500)
            },
            gameNumber: 1);

        // Jogo 2: Manual - Derrota do Time A
        series.RecordGameManual(teamBId, 1800, 10, 25, gameNumber: 2);

        // Jogo 3: W.O. - Vitória do Time A
        series.UpdateGameWalkover(3, teamAId);

        var tRepo = new StubTournamentRepo(new[] { tournament });
        var dRepo = new StubDraftRepo(new[] { draft });
        var mRepo = new StubMatchRepo(new[] { series });

        var resolver = new PlayerParticipationResolver();
        var aggregator = new PlayerStatsAggregator();

        var profile = CreateProfile();

        // 1. Stats Gerais
        var statsHandler = new GetPlayerStatsHandler(tRepo, dRepo, mRepo, resolver, aggregator);
        var stats = await statsHandler.Handle(new GetPlayerStatsQuery(playerId, profile), CancellationToken.None);

        Assert.Equal(3, stats.Summary.TotalGames); // 1 Replay + 1 Manual + 1 W.O.
        Assert.Equal(2, stats.Summary.Wins);
        Assert.Equal(1, stats.Summary.Losses);
        Assert.Equal(66.7, stats.Summary.WinRate);
        // KDA médio vem APENAS do jogo de replay
        Assert.Equal(13.0, stats.Summary.AvgKda);
        Assert.Equal(1, stats.Summary.TournamentsPlayed);
        Assert.Equal(1, stats.Summary.TitlesWon);
        Assert.Single(stats.HeroPool);
        Assert.Equal(74, stats.HeroPool[0].HeroId);
        Assert.NotNull(stats.PersonalRecords.MostKills);
        Assert.Equal(12, stats.PersonalRecords.MostKills!.Value);
        Assert.Equal(12, stats.PersonalRecords.MostKills.Kills);
        Assert.Equal(2, stats.PersonalRecords.MostKills.Deaths);
        Assert.Equal(14, stats.PersonalRecords.MostKills.Assists);
        Assert.Equal(series.Id, stats.PersonalRecords.MostKills.MatchSeriesId);

        // 2. Aba de Títulos
        var titlesHandler = new GetPlayerTitlesHandler(tRepo, dRepo, mRepo, resolver);
        var titles = await titlesHandler.Handle(new GetPlayerTitlesQuery(playerId, profile.SteamId), CancellationToken.None);
        Assert.Equal(1, titles.TotalTitles);
        Assert.Single(titles.Titles);
        Assert.Equal("Copa Tsuru #1", titles.Titles[0].TournamentName);
        Assert.Equal("Champion", titles.TournamentsHistory[0].Placement);

        // 3. Histórico de Partidas: padrão esconde W.O. e Manual
        var matchesHandler = new GetPlayerMatchesHandler(tRepo, dRepo, mRepo, resolver);
        var defaultMatches = await matchesHandler.Handle(new GetPlayerMatchesQuery(playerId, profile.SteamId), CancellationToken.None);
        Assert.Equal(1, defaultMatches.TotalCount);
        Assert.False(defaultMatches.Items[0].IsWalkover);
        Assert.Equal("ReplayParser", defaultMatches.Items[0].ResultSource);
        Assert.Equal("/uploads/banners/copa1.png", defaultMatches.Items[0].TournamentBannerUrl);

        // Com includeManual = true inclui Manual, mas ainda esconde W.O.
        var withManual = await matchesHandler.Handle(
            new GetPlayerMatchesQuery(playerId, profile.SteamId, IncludeManual: true),
            CancellationToken.None);
        Assert.Equal(2, withManual.TotalCount);
        Assert.Contains(withManual.Items, i => i.ResultSource == "Manual" && !i.IsWalkover);

        // Com includeWalkovers = true e includeManual = true exibe tudo
        var allMatches = await matchesHandler.Handle(
            new GetPlayerMatchesQuery(playerId, profile.SteamId, IncludeWalkovers: true, IncludeManual: true),
            CancellationToken.None);
        Assert.Equal(3, allMatches.TotalCount);
        Assert.Contains(allMatches.Items, i => i.IsWalkover && i.IsWin);

        // 4. MatchSeriesDto inclui TournamentName no GetMatchByIdHandler
        var matchByIdHandler = new GetMatchByIdHandler(mRepo, tRepo);
        var matchDto = await matchByIdHandler.Handle(new GetMatchByIdQuery(series.Id), CancellationToken.None);
        Assert.NotNull(matchDto);
        Assert.Equal("Copa Tsuru #1", matchDto!.TournamentName);
    }

    [Fact]
    public async Task PlayersController_WhenTargetPlayerIsInactive_ShouldReturn404NotFound()
    {
        var inactiveId = Guid.NewGuid();
        var sender = new StubSender(new MemberDto(
            inactiveId, "x@x.com", "Inactive", null, null, null, null, null, null, null,
            Array.Empty<string>(), null, "User", false, IsActive: false));

        var controller = new PlayersController(sender);
        var result = await controller.GetStats(inactiveId.ToString(), null, CancellationToken.None);

        Assert.IsType<NotFoundObjectResult>(result.Result);
    }

    [Fact]
    public async Task PlayersController_WhenQueriedByNick_ShouldResolveToGuidAndReturnStats_Or404IfInactive()
    {
        var activeId = Guid.NewGuid();
        var activeMember = new MemberDto(
            activeId, "a@a.com", "Miracle_99", null, null, null, null, null, null, null,
            Array.Empty<string>(), null, "User", false, IsActive: true);

        var inactiveMember = new MemberDto(
            Guid.NewGuid(), "b@b.com", "Banned_Player", null, null, null, null, null, null, null,
            Array.Empty<string>(), null, "User", false, IsActive: false);

        var sender = new StubSender(activeMember, inactiveMember);
        var controller = new PlayersController(sender);

        var okResult = await controller.GetStats("Miracle_99", null, CancellationToken.None);
        var okObject = Assert.IsType<OkObjectResult>(okResult.Result);
        var dto = Assert.IsType<PlayerStatsDto>(okObject.Value);
        Assert.Equal("Miracle_99", dto.Profile.DisplayName);

        // Passar GUID na rota não é mais aceito (retorna 404)
        var guidNotFoundResult = await controller.GetStats(activeId.ToString(), null, CancellationToken.None);
        Assert.IsType<NotFoundObjectResult>(guidNotFoundResult.Result);

        var notFoundResult = await controller.GetStats("Banned_Player", null, CancellationToken.None);
        Assert.IsType<NotFoundObjectResult>(notFoundResult.Result);
    }

    [Theory]
    [InlineData("eu.souza")]
    [InlineData("Master Admin")]
    public async Task PlayersController_WhenQueriedByLegacyDisplayNameWithDotOrSpace_ShouldResolveAndReturn200(string legacyNick)
    {
        var member = new MemberDto(
            Guid.NewGuid(), "legacy@dota.local", legacyNick, null, null, null, null, null, null, null,
            Array.Empty<string>(), null, "User", false, IsActive: true);

        var controller = new PlayersController(new StubSender(member));

        var okResult = await controller.GetStats(legacyNick, null, CancellationToken.None);
        var okObject = Assert.IsType<OkObjectResult>(okResult.Result);
        var dto = Assert.IsType<PlayerStatsDto>(okObject.Value);
        Assert.Equal(legacyNick, dto.Profile.DisplayName);
    }

    [Theory]
    [InlineData("Gabriel_01", true)]
    [InlineData("Pro-Player", true)]
    [InlineData("eu.souza", true)]
    [InlineData("Com Espaco", false)]
    [InlineData("Nick@Especial", false)]
    [InlineData("Nick/Barra", false)]
    public void RegisterWithInvitationValidator_ShouldAllowOnlyAlphanumericDashAndUnderscoreInDisplayName(
        string displayName,
        bool expectedValid)
    {
        var validator = new RegisterWithInvitationValidator();
        var cmd = new RegisterWithInvitationCommand(
            "INVITE-123",
            "SenhaForte123!",
            displayName,
            "player@dota.local",
            76561198052079950UL);

        var validation = validator.Validate(cmd);
        Assert.Equal(expectedValid, validation.IsValid);
    }

    [Theory]
    [InlineData(typeof(TournamentsController))]
    [InlineData(typeof(MatchesController))]
    [InlineData(typeof(DraftController))]
    [InlineData(typeof(ProMatchesController))]
    [InlineData(typeof(PlayersController))]
    [InlineData(typeof(TournamentDraftHub))]
    public void BusinessControllersAndHub_ShouldRequireAuthorizeAndHaveNoAllowAnonymous(Type targetType)
    {
        var hasAuthorize = targetType.GetCustomAttributes(typeof(AuthorizeAttribute), inherit: true).Length > 0;
        Assert.True(hasAuthorize, $"{targetType.Name} deve exigir [Authorize].");

        var classAllowAnonymous = targetType.GetCustomAttributes(typeof(AllowAnonymousAttribute), inherit: true).Length > 0;
        Assert.False(classAllowAnonymous, $"{targetType.Name} não pode ter [AllowAnonymous] na classe.");

        var methodsWithAllowAnonymous = targetType
            .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(m => m.GetCustomAttributes(typeof(AllowAnonymousAttribute), inherit: true).Length > 0)
            .Select(m => m.Name)
            .ToList();

        Assert.Empty(methodsWithAllowAnonymous);
    }

    private sealed class StubTournamentRepo(IReadOnlyList<Tournament> items) : ITournamentRepository
    {
        public Task<Tournament?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) => Task.FromResult(items.FirstOrDefault(t => t.Id == id));
        public Task<IReadOnlyList<Tournament>> GetAllAsync(CancellationToken cancellationToken = default) => Task.FromResult(items);
        public Task AddAsync(Tournament tournament, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task UpdateAsync(Tournament tournament, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task DeleteAsync(Tournament tournament, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class StubDraftRepo(IReadOnlyList<DraftSession> items) : IDraftSessionRepository
    {
        public Task<DraftSession?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) => Task.FromResult(items.FirstOrDefault(d => d.Id == id));
        public Task<DraftSession?> GetByTournamentIdAsync(Guid tournamentId, CancellationToken cancellationToken = default) => Task.FromResult(items.FirstOrDefault(d => d.TournamentId == tournamentId));
        public Task<IReadOnlyList<DraftSession>> GetAllAsync(CancellationToken cancellationToken = default) => Task.FromResult(items);
        public Task AddAsync(DraftSession session, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task UpdateAsync(DraftSession session, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task DeleteAsync(DraftSession session, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class StubMatchRepo(IReadOnlyList<MatchSeries> items) : IMatchSeriesRepository
    {
        public Task<MatchSeries?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) => Task.FromResult(items.FirstOrDefault(m => m.Id == id));
        public Task<IReadOnlyList<MatchSeries>> GetByTournamentIdAsync(Guid tournamentId, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<MatchSeries>>(items.Where(m => m.TournamentId == tournamentId).ToList());
        public Task<IReadOnlyList<MatchSeries>> GetAllAsync(CancellationToken cancellationToken = default) => Task.FromResult(items);
        public Task AddAsync(MatchSeries series, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task AddRangeAsync(IEnumerable<MatchSeries> seriesList, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task UpdateAsync(MatchSeries series, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task RemoveRangeAsync(IEnumerable<MatchSeries> seriesList, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class StubSender(params MemberDto[] members) : ISender
    {
        public Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellationToken = default)
        {
            if (request is GetMemberByIdQuery byId)
            {
                var found = members.FirstOrDefault(m => m.UserId == byId.UserId);
                return Task.FromResult((TResponse)(object)(found is not null
                    ? BuildingBlocks.Domain.Result.Success(found)
                    : BuildingBlocks.Domain.Result.Failure<MemberDto>("Membro não encontrado.")));
            }

            if (request is GetMemberByDisplayNameQuery byNick)
            {
                var found = members.FirstOrDefault(m =>
                    string.Equals(m.DisplayName, byNick.DisplayName, StringComparison.OrdinalIgnoreCase));
                return Task.FromResult((TResponse)(object)(found is not null
                    ? BuildingBlocks.Domain.Result.Success(found)
                    : BuildingBlocks.Domain.Result.Failure<MemberDto>("Membro não encontrado.")));
            }

            if (request is GetPlayerStatsQuery statsQuery)
            {
                var emptySummary = new PlayerOverviewSummaryDto(0, 0, 0, 0, 0, 0, 0);
                var emptyRecords = new PlayerPersonalRecordsDto(null, null, null, null, null, null, null, null);
                var dto = new PlayerStatsDto(
                    statsQuery.Profile,
                    statsQuery.TournamentId,
                    emptySummary,
                    Array.Empty<PlayerHeroPoolItemDto>(),
                    emptyRecords,
                    Array.Empty<PlayerTournamentOptionDto>());
                return Task.FromResult((TResponse)(object)dto);
            }

            throw new NotSupportedException();
        }

        public Task Send<TRequest>(TRequest request, CancellationToken cancellationToken = default) where TRequest : IRequest => Task.CompletedTask;
        public Task<object?> Send(object request, CancellationToken cancellationToken = default) => Task.FromResult<object?>(null);
        public IAsyncEnumerable<TResponse> CreateStream<TResponse>(IStreamRequest<TResponse> request, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public IAsyncEnumerable<object?> CreateStream(object request, CancellationToken cancellationToken = default) => throw new NotImplementedException();
    }

    [Fact]
    public void ResolveParticipations_ShouldAwardTop3InDoubleEliminationUsingLfSlot_AndInSingleEliminationUsingSfSlots()
    {
        var resolver = new PlayerParticipationResolver();

        var p1 = Guid.NewGuid();
        var p2 = Guid.NewGuid();
        var p3 = Guid.NewGuid();
        var p4 = Guid.NewGuid();
        var t1 = Guid.NewGuid();
        var t2 = Guid.NewGuid();
        var t3 = Guid.NewGuid();
        var t4 = Guid.NewGuid();

        static DraftTeam MakeTeam(Guid teamId, Guid captainId, string name)
        {
            var dt = new DraftTeam(captainId, name, null);
            typeof(DraftTeam).GetProperty("Id")!.SetValue(dt, teamId);
            dt.Rename(name);
            return dt;
        }

        static void AddTeamsToDraft(DraftSession draft, params DraftTeam[] teams)
        {
            var field = typeof(DraftSession).GetField("_teams", BindingFlags.NonPublic | BindingFlags.Instance)!;
            var list = (List<DraftTeam>)field.GetValue(draft)!;
            list.AddRange(teams);
        }

        // 1. Double Elimination com SlotCode "LF" (padrão de DoubleEliminationBracketBuilder)
        var doubleElim = new Tournament(
            "Double Elim Cup",
            TournamentFormatConfig.Create(TournamentType.DirectPlayoffs, PlayoffFormat.DoubleElimination, 4, 1).Value,
            SeriesConfig.Create(null, SeriesFormat.Bo3, SeriesFormat.Bo3).Value);
        doubleElim.AddTeam(t1, "T1");
        doubleElim.AddTeam(t2, "T2");
        doubleElim.AddTeam(t3, "T3");
        doubleElim.AddTeam(t4, "T4");
        doubleElim.Start();
        doubleElim.CrownChampion(t1, "T1");
        doubleElim.Complete();

        var deDraft = new DraftSession(doubleElim.Id, 4);
        AddTeamsToDraft(deDraft, MakeTeam(t1, p1, "T1"), MakeTeam(t2, p2, "T2"), MakeTeam(t3, p3, "T3"), MakeTeam(t4, p4, "T4"));

        var deLf = new MatchSeries(doubleElim.Id, "LF", SeriesFormat.Bo3, round: 2);
        deLf.AssignTeams(t2, "T2", t3, "T3");
        deLf.RecordGameManual(t2, 1800, 20, 10, gameNumber: 1);
        deLf.RecordGameManual(t2, 1800, 20, 10, gameNumber: 2);

        var deGf = new MatchSeries(doubleElim.Id, "GF", SeriesFormat.Bo3, round: 3);
        deGf.AssignTeams(t1, "T1", t2, "T2");
        deGf.RecordGameManual(t1, 1800, 20, 10, gameNumber: 1);
        deGf.RecordGameManual(t1, 1800, 20, 10, gameNumber: 2);

        // 2. Single Elimination com SlotCodes "SF1" e "SF2"
        var singleElim = new Tournament(
            "Single Elim Cup",
            TournamentFormatConfig.Create(TournamentType.DirectPlayoffs, PlayoffFormat.SingleElimination, 4, 1).Value,
            SeriesConfig.Create(null, SeriesFormat.Bo3, SeriesFormat.Bo3).Value);
        singleElim.AddTeam(t1, "T1");
        singleElim.AddTeam(t2, "T2");
        singleElim.AddTeam(t3, "T3");
        singleElim.AddTeam(t4, "T4");
        singleElim.Start();
        singleElim.CrownChampion(t1, "T1");
        singleElim.Complete();

        var seDraft = new DraftSession(singleElim.Id, 4);
        AddTeamsToDraft(seDraft, MakeTeam(t1, p1, "T1"), MakeTeam(t2, p2, "T2"), MakeTeam(t3, p3, "T3"), MakeTeam(t4, p4, "T4"));

        var seSf1 = new MatchSeries(singleElim.Id, "SF1", SeriesFormat.Bo3, round: 1);
        seSf1.AssignTeams(t1, "T1", t4, "T4");
        seSf1.RecordGameManual(t1, 1800, 20, 10, gameNumber: 1);
        seSf1.RecordGameManual(t1, 1800, 20, 10, gameNumber: 2);

        var seSf2 = new MatchSeries(singleElim.Id, "SF2", SeriesFormat.Bo3, round: 1);
        seSf2.AssignTeams(t2, "T2", t3, "T3");
        seSf2.RecordGameManual(t2, 1800, 20, 10, gameNumber: 1);
        seSf2.RecordGameManual(t2, 1800, 20, 10, gameNumber: 2);

        var seGf = new MatchSeries(singleElim.Id, "GF", SeriesFormat.Bo3, round: 2);
        seGf.AssignTeams(t1, "T1", t2, "T2");
        seGf.RecordGameManual(t1, 1800, 20, 10, gameNumber: 1);
        seGf.RecordGameManual(t1, 1800, 20, 10, gameNumber: 2);

        var tournaments = new[] { doubleElim, singleElim };
        var drafts = new[] { deDraft, seDraft };
        var series = new[] { deLf, deGf, seSf1, seSf2, seGf };

        Assert.Equal("Top3", resolver.ResolveParticipations(p3, null, tournaments, drafts, series)
            .Single(p => p.Tournament.Id == doubleElim.Id).Placement);
        Assert.Equal("Participant", resolver.ResolveParticipations(p4, null, tournaments, drafts, series)
            .Single(p => p.Tournament.Id == doubleElim.Id).Placement);

        Assert.Equal("Top3", resolver.ResolveParticipations(p3, null, tournaments, drafts, series)
            .Single(p => p.Tournament.Id == singleElim.Id).Placement);
        Assert.Equal("Top3", resolver.ResolveParticipations(p4, null, tournaments, drafts, series)
            .Single(p => p.Tournament.Id == singleElim.Id).Placement);
    }
}
