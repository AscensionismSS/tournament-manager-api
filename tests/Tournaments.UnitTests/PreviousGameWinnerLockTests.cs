using BuildingBlocks.Domain;
using Tournaments.Application.Common.Services;
using Tournaments.Application.Features.Matches.RecordManualResult;
using Tournaments.Application.Features.Matches.RecordReplayResult;
using Tournaments.Application.Features.Matches.UpdateGameResult;
using Tournaments.Application.Features.Matches.UpdateGameWalkover;
using Tournaments.Contracts.Replay;
using Tournaments.Domain.Entities;
using Tournaments.Domain.Enums;
using Tournaments.Domain.ValueObjects;
using Tournaments.Infrastructure.Repositories;
using Xunit;

namespace Tournaments.UnitTests;

public class PreviousGameWinnerLockTests
{
    private const string ExpectedLockMessage =
        "Não é possível alterar o vencedor de um mapa anterior enquanto houver mapas seguintes registrados. Desfaça os mapas seguintes ou reverta a série.";

    [Fact]
    public void Bo1_AllowWinnerChange_OnGame1_AcrossAllUpdateModes()
    {
        var series = new MatchSeries(Guid.NewGuid(), "SF1", SeriesFormat.Bo1);
        var teamA = Guid.NewGuid();
        var teamB = Guid.NewGuid();
        series.AssignTeams(teamA, "Alpha", teamB, "Beta");

        series.RecordGameManual(teamA, 1800, 20, 10);
        Assert.Equal(teamA, series.WinnerTeamId);

        // Manual
        series.UpdateGame(1, teamB, 1900, 12, 25);
        Assert.Equal(teamB, series.WinnerTeamId);
        Assert.Equal(0, series.ScoreTeamA);
        Assert.Equal(1, series.ScoreTeamB);

        // Replay
        series.UpdateGameFromReplay(1, teamA, 2000, 28, 14, 123456L, null);
        Assert.Equal(teamA, series.WinnerTeamId);
        Assert.Equal(1, series.ScoreTeamA);
        Assert.Equal(0, series.ScoreTeamB);

        // Walkover
        series.UpdateGameWalkover(1, teamB);
        Assert.Equal(teamB, series.WinnerTeamId);
        Assert.Equal(0, series.ScoreTeamA);
        Assert.Equal(1, series.ScoreTeamB);
    }

    [Fact]
    public void Bo2_BlocksWinnerChangeOnGame1_AllowsSameWinnerEditAndGame2WinnerChange()
    {
        var series = new MatchSeries(Guid.NewGuid(), "G1-M1", SeriesFormat.Bo2);
        var teamA = Guid.NewGuid();
        var teamB = Guid.NewGuid();
        series.AssignTeams(teamA, "Alpha", teamB, "Beta");

        series.RecordGameReplay(teamA, 1800, 25, 10, 1001L, null);
        series.RecordGameReplay(teamA, 1900, 22, 12, 1002L, null);
        Assert.Equal(2, series.ScoreTeamA);
        Assert.Equal(0, series.ScoreTeamB);
        Assert.Equal(MatchSeriesStatus.Completed, series.Status);

        // Trocar vencedor do G1 é bloqueado nos 3 modos
        var exManual = Assert.Throws<DomainException>(() => series.UpdateGame(1, teamB, 1850, 10, 25));
        Assert.Equal(ExpectedLockMessage, exManual.Message);

        var exReplay = Assert.Throws<DomainException>(() => series.UpdateGameFromReplay(1, teamB, 1850, 10, 25, 1001L, null));
        Assert.Equal(ExpectedLockMessage, exReplay.Message);

        var exWo = Assert.Throws<DomainException>(() => series.UpdateGameWalkover(1, teamB));
        Assert.Equal(ExpectedLockMessage, exWo.Message);

        // Editar G1 mantendo o mesmo vencedor (teamA) é permitido
        series.UpdateGame(1, teamA, 1850, 30, 11);
        series.UpdateGameFromReplay(1, teamA, 1860, 31, 12, 1001L, null);
        Assert.Equal(2, series.ScoreTeamA);
        Assert.Equal(0, series.ScoreTeamB);
        Assert.Equal(MatchSeriesStatus.Completed, series.Status);

        // Trocar vencedor do G2 (último mapa) é permitido -> empate 1-1 Completed
        series.UpdateGameFromReplay(2, teamB, 2100, 14, 33, 1002L, null);
        Assert.Equal(1, series.ScoreTeamA);
        Assert.Equal(1, series.ScoreTeamB);
        Assert.Equal(MatchSeriesStatus.Completed, series.Status);
        Assert.Null(series.WinnerTeamId);
        Assert.Null(series.LoserTeamId);
    }

    [Fact]
    public void Bo3_BlocksWinnerChangeOnPreviousGames_AllowsSameWinnerAndLastGameChange()
    {
        var series = new MatchSeries(Guid.NewGuid(), "SF1", SeriesFormat.Bo3);
        var teamA = Guid.NewGuid();
        var teamB = Guid.NewGuid();
        series.AssignTeams(teamA, "Alpha", teamB, "Beta");

        series.RecordGameManual(teamA, 1800, 25, 10);
        series.RecordGameManual(teamB, 1900, 12, 28);
        series.RecordGameManual(teamA, 2000, 30, 15);
        Assert.Equal(2, series.ScoreTeamA);
        Assert.Equal(1, series.ScoreTeamB);
        Assert.Equal(MatchSeriesStatus.Completed, series.Status);

        // G1 e G2 bloqueados para troca de vencedor (evita 3-0 impossível em Bo3)
        Assert.Equal(ExpectedLockMessage, Assert.Throws<DomainException>(() => series.UpdateGame(1, teamB, 1800, 10, 25)).Message);
        Assert.Equal(ExpectedLockMessage, Assert.Throws<DomainException>(() => series.UpdateGameFromReplay(2, teamA, 1900, 28, 12, 2002L, null)).Message);
        Assert.Equal(ExpectedLockMessage, Assert.Throws<DomainException>(() => series.UpdateGameWalkover(2, teamA)).Message);

        // Editar G1 e G2 mantendo vencedor funciona
        series.UpdateGame(1, teamA, 1820, 27, 11);
        series.UpdateGameFromReplay(2, teamB, 1920, 14, 29, 2002L, null);
        Assert.Equal(2, series.ScoreTeamA);
        Assert.Equal(1, series.ScoreTeamB);
        Assert.Equal(MatchSeriesStatus.Completed, series.Status);

        // Trocar vencedor do G3 (último mapa) funciona -> 1-2 Team B
        series.UpdateGame(3, teamB, 2100, 16, 32);
        Assert.Equal(1, series.ScoreTeamA);
        Assert.Equal(2, series.ScoreTeamB);
        Assert.Equal(MatchSeriesStatus.Completed, series.Status);
        Assert.Equal(teamB, series.WinnerTeamId);
        Assert.Equal(teamA, series.LoserTeamId);
    }

    [Fact]
    public void Bo5_BlocksWinnerChangeOnPreviousGames_AllowsSameWinnerAndLastGameChange()
    {
        var series = new MatchSeries(Guid.NewGuid(), "GF", SeriesFormat.Bo5);
        var teamA = Guid.NewGuid();
        var teamB = Guid.NewGuid();
        series.AssignTeams(teamA, "Alpha", teamB, "Beta");

        series.RecordGameReplay(teamA, 1800, 25, 10, 3001L, null);
        series.RecordGameReplay(teamA, 1900, 24, 12, 3002L, null);
        series.RecordGameReplay(teamB, 2000, 15, 30, 3003L, null);
        series.RecordGameReplay(teamA, 2100, 28, 18, 3004L, null);
        Assert.Equal(3, series.ScoreTeamA);
        Assert.Equal(1, series.ScoreTeamB);
        Assert.Equal(MatchSeriesStatus.Completed, series.Status);

        // G1, G2 e G3 bloqueados para troca de vencedor (evita 4-0 impossível em Bo5)
        Assert.Equal(ExpectedLockMessage, Assert.Throws<DomainException>(() => series.UpdateGame(1, teamB, 1800, 10, 25)).Message);
        Assert.Equal(ExpectedLockMessage, Assert.Throws<DomainException>(() => series.UpdateGameWalkover(2, teamB)).Message);
        Assert.Equal(ExpectedLockMessage, Assert.Throws<DomainException>(() => series.UpdateGameFromReplay(3, teamA, 2000, 30, 15, 3003L, null)).Message);

        // Editar G1, G2 e G3 mantendo o mesmo vencedor é permitido
        series.UpdateGame(1, teamA, 1810, 26, 11);
        series.UpdateGameWalkover(2, teamA);
        series.UpdateGameFromReplay(3, teamB, 2020, 16, 31, 3003L, null);
        Assert.Equal(3, series.ScoreTeamA);
        Assert.Equal(1, series.ScoreTeamB);
        Assert.Equal(MatchSeriesStatus.Completed, series.Status);

        // Trocar vencedor do G4 (último mapa) funciona -> 2-2 InProgress
        series.UpdateGame(4, teamB, 2200, 19, 34);
        Assert.Equal(2, series.ScoreTeamA);
        Assert.Equal(2, series.ScoreTeamB);
        Assert.Equal(MatchSeriesStatus.InProgress, series.Status);
        Assert.Null(series.WinnerTeamId);
    }

    [Fact]
    public async Task ApplicationHandlers_WhenBlockedOnPreviousGame_DoNotUndoDownstreamProgression()
    {
        var tournamentRepo = new InMemoryTournamentRepository();
        var matchRepo = new InMemoryMatchSeriesRepository();
        var progressionService = new BracketProgressionService(tournamentRepo, matchRepo);

        var tournament = new Tournament(
            "Lock Guard Cup",
            TournamentFormatConfig.Create(TournamentType.DirectPlayoffs, PlayoffFormat.SingleElimination, 4).Value!,
            SeriesConfig.Create(SeriesFormat.Bo3, SeriesFormat.Bo3, SeriesFormat.Bo5).Value!);
        await tournamentRepo.AddAsync(tournament);

        var teamA = Guid.NewGuid();
        var teamB = Guid.NewGuid();

        var seriesSF1 = new MatchSeries(tournament.Id, "SF1", SeriesFormat.Bo3);
        seriesSF1.AssignTeams(teamA, "Alpha", teamB, "Beta");
        seriesSF1.RecordGameManual(teamA, 1800, 25, 10);
        seriesSF1.RecordGameManual(teamA, 1900, 27, 12);
        await matchRepo.AddAsync(seriesSF1);

        await progressionService.ProgressBracketAsync(seriesSF1);

        var seriesGF = new MatchSeries(tournament.Id, "GF", SeriesFormat.Bo5);
        seriesGF.AssignTeamA(teamA, "Alpha");
        await matchRepo.AddAsync(seriesGF);

        var updateManualHandler = new UpdateGameResultHandler(matchRepo, progressionService);
        var updateWalkoverHandler = new UpdateGameWalkoverHandler(matchRepo, progressionService);
        var recordManualHandler = new RecordManualResultHandler(matchRepo, progressionService);
        var recordReplayHandler = new RecordReplayResultHandler(matchRepo, progressionService);

        // Todos os 4 handlers devem bloquear troca de vencedor no Jogo 1 e preservar GF intacta
        var ex1 = await Assert.ThrowsAsync<DomainException>(() =>
            updateManualHandler.Handle(new UpdateGameResultCommand(seriesSF1.Id, 1, teamB, 1850, 10, 25), CancellationToken.None));
        Assert.Equal(ExpectedLockMessage, ex1.Message);

        var ex2 = await Assert.ThrowsAsync<DomainException>(() =>
            updateWalkoverHandler.Handle(new UpdateGameWalkoverCommand(seriesSF1.Id, 1, teamB), CancellationToken.None));
        Assert.Equal(ExpectedLockMessage, ex2.Message);

        var ex3 = await Assert.ThrowsAsync<DomainException>(() =>
            recordManualHandler.Handle(new RecordManualResultCommand(seriesSF1.Id, teamB, 1850, 10, 25, GameNumber: 1), CancellationToken.None));
        Assert.Equal(ExpectedLockMessage, ex3.Message);

        var ex4 = await Assert.ThrowsAsync<DomainException>(() =>
            recordReplayHandler.Handle(new RecordReplayResultCommand(new MatchResultIngestionDto(
                seriesSF1.Id, 1, teamB, 1850, 10, 25, 999001L, null)), CancellationToken.None));
        Assert.Equal(ExpectedLockMessage, ex4.Message);

        var gfAfter = await matchRepo.GetByIdAsync(seriesGF.Id);
        Assert.NotNull(gfAfter);
        Assert.Equal(teamA, gfAfter.TeamAId);
        Assert.Equal("Alpha", gfAfter.TeamAName);

        var sf1After = await matchRepo.GetByIdAsync(seriesSF1.Id);
        Assert.NotNull(sf1After);
        Assert.Equal(2, sf1After.ScoreTeamA);
        Assert.Equal(0, sf1After.ScoreTeamB);
        Assert.Equal(MatchSeriesStatus.Completed, sf1After.Status);
        Assert.Equal(teamA, sf1After.WinnerTeamId);
    }
}
