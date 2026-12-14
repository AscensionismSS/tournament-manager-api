using BuildingBlocks.Domain;
using Tournaments.Application.Common.Interfaces;
using Tournaments.Application.Common.Services;
using Tournaments.Application.Features.Matches.ApprovePendingReplaySubmission;
using Tournaments.Application.Features.Matches.GetMatchById;
using Tournaments.Application.Features.Matches.GetPendingReplaySubmissions;
using Tournaments.Application.Features.Matches.GetTournamentMatches;
using Tournaments.Application.Features.Matches.RecordManualResult;
using Tournaments.Application.Features.Matches.RecordReplayResult;
using Tournaments.Application.Features.Matches.RejectPendingReplaySubmission;
using Tournaments.Application.Features.Matches.UploadMatchReplay;
using Tournaments.Application.Features.Tournaments.AdvanceToPlayoffs;
using Tournaments.Application.Features.Tournaments.GetTournamentById;
using Tournaments.Contracts.Replay;
using Tournaments.Domain.Entities;
using Tournaments.Domain.Enums;
using Tournaments.Domain.Repositories;
using Tournaments.Domain.ValueObjects;
using Tournaments.Infrastructure.Repositories;
using Xunit;

namespace Tournaments.UnitTests;

public class CaptainReplayApprovalTests
{
    private static (Tournament Tournament, DraftSession Draft, MatchSeries Series, Guid CaptainAId, Guid CaptainBId) SetupMatchContext(
        SeriesFormat format = SeriesFormat.Bo3)
    {
        var fmt = TournamentFormatConfig.Create(TournamentType.GroupStageAndPlayoffs, PlayoffFormat.SingleElimination, 4, 1).Value;
        var seriesCfg = SeriesConfig.Create(format, SeriesFormat.Bo3, SeriesFormat.Bo5).Value;
        var tournament = new Tournament("Copa Aprovação", fmt, seriesCfg);

        var draft = new DraftSession(tournament.Id, 4);
        var capA = Guid.NewGuid();
        var capB = Guid.NewGuid();
        var capC = Guid.NewGuid();
        var capD = Guid.NewGuid();

        var players = new List<(Guid Id, string SteamId)>
        {
            (capA, "76561198000000001"),
            (capB, "76561198000000006"),
            (capC, "76561198000000011"),
            (capD, "76561198000000016")
        };

        for (int i = 0; i < players.Count; i++)
        {
            draft.AddPlayerToPool(players[i].Id, $"Cap{i}", players[i].SteamId, null, null, null, null);
        }

        var extraPlayers = new List<(Guid Id, string SteamId)>();
        for (int i = 0; i < 16; i++)
        {
            var id = Guid.NewGuid();
            var steamId = (76561198000000100 + i).ToString();
            extraPlayers.Add((id, steamId));
            draft.AddPlayerToPool(id, $"Player{i}", steamId, null, null, null, null);
        }

        var teams = draft.Teams.ToList();
        for (int i = 0; i < 4; i++)
        {
            draft.SelectCaptain(players[i].Id, draft.DraftVersion, teams[i].Id);
        }

        draft.FinalizeCaptainOrder(
            PickOrderType.Manual,
            teams.Select(t => t.Id).ToArray(),
            draft.DraftVersion);

        // Give Team 0 and Team 1 specific SteamIDs for the stub replay parser
        // Replace extraPlayers on teams sequentially
        for (int i = 0; i < 16; i++)
        {
            draft.PickStarterPlayer(extraPlayers[i].Id, draft.DraftVersion);
        }

        draft.CompleteDraft(draft.DraftVersion);

        foreach (var team in draft.Teams)
        {
            tournament.AddTeam(team.Id, team.Name);
        }
        tournament.Start();

        var teamA = draft.Teams.First();
        var teamB = draft.Teams.Skip(1).First();

        var series = new MatchSeries(tournament.Id, "G_R1_M1", format);
        series.AssignTeams(teamA.Id, teamA.Name, teamB.Id, teamB.Name);

        return (tournament, draft, series, teamA.CaptainId!.Value, teamB.CaptainId!.Value);
    }

    private static IDotaReplayParserService CreateStubParserForTeams(DraftTeam teamA, DraftTeam teamB, long matchId = 900001)
    {
        var radPlayers = teamA.Starters.Select((p, idx) => new ParseGoDotaPlayerDto
        {
            SteamId = long.Parse(p.ExternalUserId!),
            HeroId = idx + 1,
            Kills = 5,
            Deaths = 1,
            Assists = 10,
            NetWorth = 15000,
            Gpm = 500,
            Xpm = 550
        }).ToList();

        var direPlayers = teamB.Starters.Select((p, idx) => new ParseGoDotaPlayerDto
        {
            SteamId = long.Parse(p.ExternalUserId!),
            HeroId = idx + 10,
            Kills = 1,
            Deaths = 5,
            Assists = 2,
            NetWorth = 9000,
            Gpm = 300,
            Xpm = 320
        }).ToList();

        var parsed = new ParseGoDotaOutputDto
        {
            Sumario = new ParseGoDotaSummaryDto
            {
                MatchId = matchId,
                DuracaoSegundos = 1850,
                Vencedor = "Radiant",
                PlacarRadiant = 25,
                PlacarDire = 5,
                DataHoraInicio = DateTimeOffset.UtcNow.ToString("O")
            },
            JogadoresEEventos = new ParseGoDotaPlayersAndEventsDto
            {
                Radiant = radPlayers,
                Dire = direPlayers
            }
        };

        return new StubParser(parsed);
    }

    [Fact]
    public async Task CaptainUpload_QueuesPending_BlocksDuplicate_And_AdminCanApprove()
    {
        var (tournament, draft, series, capAId, _) = SetupMatchContext();
        var teamA = draft.Teams.First(t => t.Id == series.TeamAId);
        var teamB = draft.Teams.First(t => t.Id == series.TeamBId);

        var tournamentRepo = new InMemoryTournamentRepository();
        await tournamentRepo.AddAsync(tournament);
        var draftRepo = new InMemoryDraftSessionRepository();
        await draftRepo.AddAsync(draft);
        var matchRepo = new InMemoryMatchSeriesRepository();
        await matchRepo.AddAsync(series);
        var pendingRepo = new InMemoryPendingReplaySubmissionRepository();

        var progression = new BracketProgressionService(tournamentRepo, matchRepo);
        var recordHandler = new RecordReplayResultHandler(matchRepo, progression);
        var sender = new TestSender(req => recordHandler.Handle((RecordReplayResultCommand)req, CancellationToken.None));
        var parser = CreateStubParserForTeams(teamA, teamB, matchId: 900001);

        var uploadHandler = new UploadMatchReplayHandler(
            matchRepo, draftRepo, tournamentRepo, parser, sender, pendingSubmissionRepository: pendingRepo);

        using var stream = new MemoryStream(new byte[64]);
        var result = await uploadHandler.Handle(
            new UploadMatchReplayCommand(series.Id, stream, "match.dem", capAId, 1, IsAdmin: false),
            CancellationToken.None);

        Assert.True(result.IsPendingApproval);
        Assert.NotNull(result.PendingSubmissionId);
        Assert.Empty(series.Games);
        Assert.Equal(0, series.ScoreTeamA);

        // HasPendingSubmission is true in match queries
        var matchesSummary = await new GetTournamentMatchesHandler(matchRepo, tournamentRepo, pendingRepo)
            .Handle(new GetTournamentMatchesQuery(tournament.Id), CancellationToken.None);
        Assert.True(matchesSummary.Single().HasPendingSubmission);

        var matchDetail = await new GetMatchByIdHandler(matchRepo, tournamentRepo, pendingRepo)
            .Handle(new GetMatchByIdQuery(series.Id), CancellationToken.None);
        Assert.True(matchDetail!.HasPendingSubmission);

        // Captain cannot re-upload while pending
        using var stream2 = new MemoryStream(new byte[64]);
        await Assert.ThrowsAsync<DomainException>(() => uploadHandler.Handle(
            new UploadMatchReplayCommand(series.Id, stream2, "match2.dem", capAId, 1, IsAdmin: false),
            CancellationToken.None));

        // Admin lists pending submissions
        var pendingList = await new GetPendingReplaySubmissionsHandler(pendingRepo, tournamentRepo, matchRepo)
            .Handle(new GetPendingReplaySubmissionsQuery(tournament.Id), CancellationToken.None);
        Assert.Single(pendingList);
        Assert.Equal(900001, pendingList[0].DotaMatchId);

        // Admin approves
        var adminId = Guid.NewGuid();
        var approveHandler = new ApprovePendingReplaySubmissionHandler(pendingRepo, matchRepo, tournamentRepo, sender);
        await approveHandler.Handle(new ApprovePendingReplaySubmissionCommand(result.PendingSubmissionId!.Value, adminId), CancellationToken.None);

        Assert.Single(series.Games);
        Assert.Equal(1, series.ScoreTeamA);

        var matchDetailAfter = await new GetMatchByIdHandler(matchRepo, tournamentRepo, pendingRepo)
            .Handle(new GetMatchByIdQuery(series.Id), CancellationToken.None);
        Assert.False(matchDetailAfter!.HasPendingSubmission);
    }

    [Fact]
    public async Task RejectPendingSubmission_ReleasesSlotForCaptainReupload()
    {
        var (tournament, draft, series, capAId, _) = SetupMatchContext();
        var teamA = draft.Teams.First(t => t.Id == series.TeamAId);
        var teamB = draft.Teams.First(t => t.Id == series.TeamBId);

        var tournamentRepo = new InMemoryTournamentRepository();
        await tournamentRepo.AddAsync(tournament);
        var draftRepo = new InMemoryDraftSessionRepository();
        await draftRepo.AddAsync(draft);
        var matchRepo = new InMemoryMatchSeriesRepository();
        await matchRepo.AddAsync(series);
        var pendingRepo = new InMemoryPendingReplaySubmissionRepository();

        var progression = new BracketProgressionService(tournamentRepo, matchRepo);
        var recordHandler = new RecordReplayResultHandler(matchRepo, progression);
        var sender = new TestSender(req => recordHandler.Handle((RecordReplayResultCommand)req, CancellationToken.None));
        var parser = CreateStubParserForTeams(teamA, teamB, matchId: 900002);

        var uploadHandler = new UploadMatchReplayHandler(
            matchRepo, draftRepo, tournamentRepo, parser, sender, pendingSubmissionRepository: pendingRepo);

        using var stream = new MemoryStream(new byte[64]);
        var first = await uploadHandler.Handle(
            new UploadMatchReplayCommand(series.Id, stream, "match.dem", capAId, 1, IsAdmin: false),
            CancellationToken.None);

        var adminId = Guid.NewGuid();
        await new RejectPendingReplaySubmissionHandler(pendingRepo)
            .Handle(new RejectPendingReplaySubmissionCommand(first.PendingSubmissionId!.Value, adminId, "Replay errado"), CancellationToken.None);

        // Captain can upload again after rejection
        using var stream2 = new MemoryStream(new byte[64]);
        var second = await uploadHandler.Handle(
            new UploadMatchReplayCommand(series.Id, stream2, "match_fixed.dem", capAId, 1, IsAdmin: false),
            CancellationToken.None);

        Assert.True(second.IsPendingApproval);
        Assert.NotEqual(first.PendingSubmissionId, second.PendingSubmissionId);
    }

    [Fact]
    public async Task AdvanceToPlayoffs_BlocksWhenPendingSubmissionExists()
    {
        var (tournament, draft, series, capAId, _) = SetupMatchContext(SeriesFormat.Bo1);
        var teamA = draft.Teams.First(t => t.Id == series.TeamAId);
        var teamB = draft.Teams.First(t => t.Id == series.TeamBId);

        // Complete the series so only the pending submission check blocks
        series.RecordGameReplay(teamA.Id, 1800, 20, 10);

        var tournamentRepo = new InMemoryTournamentRepository();
        await tournamentRepo.AddAsync(tournament);
        var matchRepo = new InMemoryMatchSeriesRepository();
        await matchRepo.AddAsync(series);
        var pendingRepo = new InMemoryPendingReplaySubmissionRepository();

        await pendingRepo.AddAsync(new PendingReplaySubmission(
            tournament.Id, series.Id, 1, capAId, 900003, teamA.Id, teamA.Name, 1800, 20, 10, "{}"));

        var advanceHandler = new AdvanceToPlayoffsHandler(
            tournamentRepo, matchRepo, pendingSubmissionRepository: pendingRepo);

        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            advanceHandler.Handle(new AdvanceToPlayoffsCommand(tournament.Id), CancellationToken.None));

        Assert.Contains("aguardando aprovação", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task AdminUpload_AppliesDirectlyWithoutPendingQueue()
    {
        var (tournament, draft, series, _, _) = SetupMatchContext();
        var teamA = draft.Teams.First(t => t.Id == series.TeamAId);
        var teamB = draft.Teams.First(t => t.Id == series.TeamBId);

        var tournamentRepo = new InMemoryTournamentRepository();
        await tournamentRepo.AddAsync(tournament);
        var draftRepo = new InMemoryDraftSessionRepository();
        await draftRepo.AddAsync(draft);
        var matchRepo = new InMemoryMatchSeriesRepository();
        await matchRepo.AddAsync(series);
        var pendingRepo = new InMemoryPendingReplaySubmissionRepository();

        var progression = new BracketProgressionService(tournamentRepo, matchRepo);
        var recordHandler = new RecordReplayResultHandler(matchRepo, progression);
        var sender = new TestSender(req => recordHandler.Handle((RecordReplayResultCommand)req, CancellationToken.None));
        var parser = CreateStubParserForTeams(teamA, teamB, matchId: 900004);

        var uploadHandler = new UploadMatchReplayHandler(
            matchRepo, draftRepo, tournamentRepo, parser, sender, pendingSubmissionRepository: pendingRepo);

        using var stream = new MemoryStream(new byte[64]);
        var result = await uploadHandler.Handle(
            new UploadMatchReplayCommand(series.Id, stream, "match.dem", Guid.NewGuid(), 1, IsAdmin: true),
            CancellationToken.None);

        Assert.False(result.IsPendingApproval);
        Assert.Null(result.PendingSubmissionId);
        Assert.Single(series.Games);
        Assert.False(await pendingRepo.HasPendingForTournamentAsync(tournament.Id));
    }

    [Fact]
    public async Task ManualResult_SupersedesPendingSubmission_And_ApproveBlocksAlreadyRecordedGame()
    {
        var (tournament, draft, series, capAId, _) = SetupMatchContext(SeriesFormat.Bo1);
        var teamA = draft.Teams.First(t => t.Id == series.TeamAId);

        var tournamentRepo = new InMemoryTournamentRepository();
        await tournamentRepo.AddAsync(tournament);
        var matchRepo = new InMemoryMatchSeriesRepository();
        await matchRepo.AddAsync(series);
        var pendingRepo = new InMemoryPendingReplaySubmissionRepository();

        var pending = new PendingReplaySubmission(
            tournament.Id, series.Id, 1, capAId, 900005, teamA.Id, teamA.Name, 1800, 20, 10, "{}");
        await pendingRepo.AddAsync(pending);

        // Stale approval blocked if series already has game/result recorded
        var manualHandler = new RecordManualResultHandler(
            matchRepo, tournamentRepo, pendingSubmissionRepository: pendingRepo);
        await manualHandler.Handle(
            new RecordManualResultCommand(series.Id, teamA.Id, 1800, 20, 10, null, null, null, null, 1),
            CancellationToken.None);

        Assert.Equal(PendingSubmissionStatus.Rejected, pending.Status);
        Assert.False(await pendingRepo.HasPendingForTournamentAsync(tournament.Id));

        // Even if another pending existed for an already-completed series, Approve blocks it
        var stalePending = new PendingReplaySubmission(
            tournament.Id, series.Id, 1, capAId, 900006, teamA.Id, teamA.Name, 1800, 20, 10, "{}");
        await pendingRepo.AddAsync(stalePending);

        var progression = new BracketProgressionService(tournamentRepo, matchRepo);
        var recordHandler = new RecordReplayResultHandler(matchRepo, progression);
        var sender = new TestSender(req => recordHandler.Handle((RecordReplayResultCommand)req, CancellationToken.None));
        var approveHandler = new ApprovePendingReplaySubmissionHandler(pendingRepo, matchRepo, tournamentRepo, sender);

        await Assert.ThrowsAsync<DomainException>(() =>
            approveHandler.Handle(new ApprovePendingReplaySubmissionCommand(stalePending.Id, Guid.NewGuid()), CancellationToken.None));
    }

    [Fact]
    public async Task GetTournamentById_ReturnsCaptainIdStartersAndReserves_AfterDraftCompleted()
    {
        var (tournament, draft, series, capAId, _) = SetupMatchContext();

        var tournamentRepo = new InMemoryTournamentRepository();
        await tournamentRepo.AddAsync(tournament);
        var draftRepo = new InMemoryDraftSessionRepository();
        await draftRepo.AddAsync(draft);

        var dto = await new GetTournamentByIdHandler(tournamentRepo, draftRepo)
            .Handle(new GetTournamentByIdQuery(tournament.Id), CancellationToken.None);

        Assert.NotNull(dto);
        Assert.Equal(4, dto!.Teams.Count);
        var teamA = dto.Teams.First(t => t.Id == series.TeamAId);
        Assert.Equal(capAId, teamA.CaptainId);
        Assert.NotNull(teamA.Starters);
        Assert.Equal(5, teamA.Starters!.Count);
        Assert.NotNull(teamA.Reserves);
    }

    private sealed class StubParser(ParseGoDotaOutputDto response) : IDotaReplayParserService
    {
        public Task<ParseGoDotaOutputDto> ParseReplayAsync(Stream replayStream, string fileName, CancellationToken cancellationToken = default)
            => Task.FromResult(response);
    }
}
