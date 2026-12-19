using System.Reflection;
using Tournaments.Application.Features.Players.GetPlayerTitles;
using Tournaments.Application.Features.Players.Services;
using Tournaments.Application.Features.Tournaments.CompleteTournament;
using Tournaments.Application.Features.Tournaments.GetTournamentAwards;
using Tournaments.Application.Features.Tournaments.Services;
using Tournaments.Domain.Entities;
using Tournaments.Domain.Enums;
using Tournaments.Domain.Repositories;
using Tournaments.Domain.ValueObjects;
using Tournaments.Infrastructure.Repositories;
using Xunit;

namespace Tournaments.UnitTests;

public class TournamentAwardsTests
{
    [Fact]
    public async Task CompleteTournament_ShouldGenerateEditionAwards_AndExposeInTournamentAndPlayerEndpoints()
    {
        var tournamentRepo = new InMemoryTournamentRepository();
        var draftRepo = new InMemoryDraftSessionRepository();
        var seriesRepo = new InMemoryMatchSeriesRepository();
        var awardRepo = new InMemoryTournamentPlayerAwardRepository();

        var tournament = new Tournament(
            "Copa Tsuru #1",
            TournamentFormatConfig.Create(TournamentType.DirectPlayoffs, PlayoffFormat.SingleElimination, 4, 1).Value,
            SeriesConfig.Create(null, SeriesFormat.Bo3, SeriesFormat.Bo3).Value,
            bannerUrl: "/uploads/banners/copa1.png");

        var teamAId = Guid.NewGuid();
        var teamBId = Guid.NewGuid();
        var teamCId = Guid.NewGuid();
        var teamDId = Guid.NewGuid();
        tournament.AddTeam(teamAId, "Team Radiant");
        tournament.AddTeam(teamBId, "Team Dire");
        tournament.AddTeam(teamCId, "Team Three");
        tournament.AddTeam(teamDId, "Team Four");
        tournament.Start();
        tournament.CrownChampion(teamAId, "Team Radiant");
        await tournamentRepo.AddAsync(tournament);

        var p1Id = Guid.NewGuid();
        var p2Id = Guid.NewGuid();
        var p3Id = Guid.NewGuid();
        var p4Id = Guid.NewGuid();

        var draft = new DraftSession(tournament.Id, 4);
        draft.AddPlayerToPool(p1Id, "Miracle-", "76561198052079950");
        draft.AddPlayerToPool(p2Id, "Puppey", "76561198052079951");
        draft.AddPlayerToPool(p3Id, "Dendi", "76561198052079952");
        draft.AddPlayerToPool(p4Id, "KuroKy", "76561198052079953");
        var teamA = new DraftTeam(p1Id, "Miracle-", "76561198052079950");
        typeof(DraftTeam).GetProperty("Id")!.SetValue(teamA, teamAId);
        teamA.Rename("Team Radiant");

        var teamB = new DraftTeam(p3Id, "Dendi", "76561198052079952");
        typeof(DraftTeam).GetProperty("Id")!.SetValue(teamB, teamBId);
        teamB.Rename("Team Dire");

        var teamC = new DraftTeam(p2Id, "Puppey", "76561198052079951");
        typeof(DraftTeam).GetProperty("Id")!.SetValue(teamC, teamCId);
        teamC.Rename("Team Three");

        var teamD = new DraftTeam(p4Id, "KuroKy", "76561198052079953");
        typeof(DraftTeam).GetProperty("Id")!.SetValue(teamD, teamDId);
        teamD.Rename("Team Four");

        var teamsField = typeof(DraftSession).GetField("_teams", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var teamsList = (List<DraftTeam>)teamsField.GetValue(draft)!;
        teamsList.AddRange([teamA, teamB, teamC, teamD]);
        await draftRepo.AddAsync(draft);

        var sf1 = new MatchSeries(tournament.Id, "SF1", SeriesFormat.Bo1, round: 1);
        sf1.AssignTeams(teamAId, "Team Radiant", teamCId, "Team Three");
        sf1.RecordGameReplay(teamAId, 1800, 30, 15, 1001, new[]
        {
            new PlayerGameStats(p1Id, teamAId, 8, 18, 1, 10, 28000, 820, 900, null, "Miracle-", "Miracle-", "Juggernaut", null, null, null, null, null, null, false, false, 2, 1, 14000, 45000, 0),
            new PlayerGameStats(p2Id, teamCId, 5, 2, 6, 22, 12000, 350, 400, null, "Puppey", "Puppey", "Crystal Maiden", null, null, null, null, null, null, false, false, 21, 5, 500, 12000, 11500)
        }, gameNumber: 1);
        await seriesRepo.AddAsync(sf1);

        var sf2 = new MatchSeries(tournament.Id, "SF2", SeriesFormat.Bo1, round: 1);
        sf2.AssignTeams(teamBId, "Team Dire", teamDId, "Team Four");
        sf2.RecordGameManual(teamBId, 1500, 20, 10, gameNumber: 1);
        await seriesRepo.AddAsync(sf2);

        var gf = new MatchSeries(tournament.Id, "GF", SeriesFormat.Bo3, round: 2);
        gf.AssignTeams(teamAId, "Team Radiant", teamBId, "Team Dire");
        gf.RecordGameReplay(teamAId, 2000, 25, 12, 1002, new[]
        {
            new PlayerGameStats(p1Id, teamAId, 1, 12, 2, 8, 25000, 750, 800, null, "Miracle-", "Miracle-", "Anti-Mage", null, null, null, null, null, null, false, false, 1, 0, 9000, 30000, 0),
            new PlayerGameStats(p3Id, teamBId, 11, 8, 5, 9, 19000, 580, 620, null, "Dendi", "Dendi", "Shadow Fiend", null, null, null, null, null, null, false, false, 3, 1, 3000, 24000, 0)
        }, gameNumber: 1);
        // Manual game without replay stats should be ignored
        gf.RecordGameManual(teamAId, 1200, 15, 5, gameNumber: 2);
        await seriesRepo.AddAsync(gf);

        var generator = new TournamentAwardsGenerator(draftRepo, seriesRepo, awardRepo);
        var completeHandler = new CompleteTournamentHandler(tournamentRepo, awardsGenerator: generator);

        await completeHandler.Handle(new CompleteTournamentCommand(tournament.Id), CancellationToken.None);

        // Idempotency check
        await generator.GenerateForCompletedTournamentAsync(tournament, CancellationToken.None);

        var getAwardsHandler = new GetTournamentAwardsHandler(tournamentRepo, draftRepo, seriesRepo, awardRepo);
        var tournamentAwards = await getAwardsHandler.Handle(new GetTournamentAwardsQuery(tournament.Id), CancellationToken.None);

        Assert.NotNull(tournamentAwards);
        Assert.Equal("Completed", tournamentAwards!.Status);
        Assert.Equal(4, tournamentAwards.Podium.Count);
        Assert.Equal("Champion", tournamentAwards.Podium[0].Placement);
        Assert.Equal("Team Radiant", tournamentAwards.Podium[0].TeamName);
        Assert.Equal("RunnerUp", tournamentAwards.Podium[1].Placement);
        Assert.Equal("Top3", tournamentAwards.Podium[2].Placement);
        Assert.Equal("Top3", tournamentAwards.Podium[3].Placement);

        Assert.Equal(8, tournamentAwards.EditionRecords.Count);
        var highestDmg = tournamentAwards.EditionRecords.Single(r => r.AwardCode == "HighestHeroDamage");
        Assert.Equal("Miracle-", highestDmg.PlayerName);
        Assert.Equal("Team Radiant", highestDmg.TeamName);
        Assert.Equal("Juggernaut", highestDmg.HeroName);
        Assert.Equal(45000, highestDmg.Value);

        var mostWards = tournamentAwards.EditionRecords.Single(r => r.AwardCode == "MostWardsPlaced");
        Assert.Equal("Puppey", mostWards.PlayerName);
        Assert.Equal("Team Three", mostWards.TeamName);
        Assert.Equal(21, mostWards.Value);

        var titlesHandler = new GetPlayerTitlesHandler(
            tournamentRepo,
            draftRepo,
            seriesRepo,
            new PlayerParticipationResolver(),
            awardRepo);

        var miracleTitles = await titlesHandler.Handle(new GetPlayerTitlesQuery(Guid.NewGuid(), "76561198052079950"), CancellationToken.None);
        Assert.Equal(1, miracleTitles.TotalTitles);
        Assert.NotNull(miracleTitles.EditionAwards);
        Assert.Equal(5, miracleTitles.EditionAwards!.Count); // HighestHeroDamage, HighestGpm, HighestKda, MostKills, HighestTowerDamage
        Assert.All(miracleTitles.EditionAwards, a =>
        {
            Assert.Equal("Copa Tsuru #1", a.TournamentName);
            Assert.Equal("Team Radiant", a.TeamName);
        });

        var dendiTitles = await titlesHandler.Handle(new GetPlayerTitlesQuery(Guid.NewGuid(), "76561198052079952"), CancellationToken.None);
        Assert.Equal(1, dendiTitles.RunnerUpCount);
        Assert.NotNull(dendiTitles.EditionAwards);
        Assert.Empty(dendiTitles.EditionAwards!);
    }

    [Fact]
    public async Task GetTournamentAwards_WhenNotCompleted_ShouldReturnEmptyPodiumAndRecords()
    {
        var tournamentRepo = new InMemoryTournamentRepository();
        var draftRepo = new InMemoryDraftSessionRepository();
        var seriesRepo = new InMemoryMatchSeriesRepository();
        var awardRepo = new InMemoryTournamentPlayerAwardRepository();

        var tournament = new Tournament(
            "Copa Aberta",
            TournamentFormatConfig.Create(TournamentType.DirectPlayoffs, PlayoffFormat.SingleElimination, 4, 1).Value,
            SeriesConfig.Create(null, SeriesFormat.Bo3, SeriesFormat.Bo3).Value);
        tournament.AddTeam(Guid.NewGuid(), "T1");
        tournament.AddTeam(Guid.NewGuid(), "T2");
        tournament.AddTeam(Guid.NewGuid(), "T3");
        tournament.AddTeam(Guid.NewGuid(), "T4");
        tournament.Start();
        await tournamentRepo.AddAsync(tournament);

        var handler = new GetTournamentAwardsHandler(tournamentRepo, draftRepo, seriesRepo, awardRepo);
        var result = await handler.Handle(new GetTournamentAwardsQuery(tournament.Id), CancellationToken.None);

        Assert.NotNull(result);
        Assert.Empty(result!.Podium);
        Assert.Empty(result.EditionRecords);
    }
}
