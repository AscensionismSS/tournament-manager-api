using BuildingBlocks.Domain;
using Tournaments.Application.Common.Interfaces;
using Tournaments.Application.Common.Services;
using Tournaments.Application.Features.Matches.RecordWalkover;
using Tournaments.Application.Features.Tournaments.CompleteTournament;
using Tournaments.Application.Features.Tournaments.CreateTournament;
using Tournaments.Application.Features.Tournaments.StartTournament;
using Tournaments.Contracts.Draft;
using Tournaments.Contracts.Tournaments;
using Tournaments.Domain.Entities;
using Tournaments.Domain.Enums;
using Tournaments.Domain.ValueObjects;
using Tournaments.Infrastructure.Repositories;
using Xunit;

namespace Tournaments.UnitTests;

public class TournamentDatesAndManualCompleteTests
{
    private static Tournament CreatePlayoffTournamentWithTeams(DateTime? startDateUtc = null)
    {
        var tournament = new Tournament(
            "Copa Datas e Finalização",
            TournamentFormatConfig.Create(TournamentType.DirectPlayoffs, PlayoffFormat.SingleElimination, 4).Value!,
            SeriesConfig.Create(null, SeriesFormat.Bo3, SeriesFormat.Bo5).Value!,
            startDateUtc: startDateUtc);

        tournament.AddTeam(Guid.NewGuid(), "Team Alpha");
        tournament.AddTeam(Guid.NewGuid(), "Team Beta");
        tournament.AddTeam(Guid.NewGuid(), "Team Gamma");
        tournament.AddTeam(Guid.NewGuid(), "Team Delta");
        return tournament;
    }

    [Fact]
    public void CreateTournamentValidator_ShouldFail_WhenStartDateIsNullOrInThePast()
    {
        var validator = new CreateTournamentValidator();

        var missingDate = new CreateTournamentCommand(
            "Copa 2026",
            TournamentType.DirectPlayoffs,
            PlayoffFormat.SingleElimination,
            4, 1, null, SeriesFormat.Bo3, SeriesFormat.Bo5,
            StartDateUtc: null);

        var pastDate = new CreateTournamentCommand(
            "Copa 2026",
            TournamentType.DirectPlayoffs,
            PlayoffFormat.SingleElimination,
            4, 1, null, SeriesFormat.Bo3, SeriesFormat.Bo5,
            StartDateUtc: DateTime.UtcNow.AddDays(-1));

        var todayDate = new CreateTournamentCommand(
            "Copa 2026",
            TournamentType.DirectPlayoffs,
            PlayoffFormat.SingleElimination,
            4, 1, null, SeriesFormat.Bo3, SeriesFormat.Bo5,
            StartDateUtc: DateTime.UtcNow.Date);

        var missingResult = validator.Validate(missingDate);
        Assert.False(missingResult.IsValid);
        Assert.Contains(missingResult.Errors, e => e.PropertyName == nameof(CreateTournamentCommand.StartDateUtc));

        var pastResult = validator.Validate(pastDate);
        Assert.False(pastResult.IsValid);
        Assert.Contains(pastResult.Errors, e => e.PropertyName == nameof(CreateTournamentCommand.StartDateUtc));

        var todayResult = validator.Validate(todayDate);
        Assert.True(todayResult.IsValid);
    }

    [Fact]
    public async Task CreateTournamentHandler_ShouldPersistStartDateUtc_AndLeaveEndDateUtcNull()
    {
        var tournamentRepo = new InMemoryTournamentRepository();
        var draftRepo = new InMemoryDraftSessionRepository();
        var handler = new CreateTournamentHandler(tournamentRepo, draftRepo);

        var expectedStart = DateTime.UtcNow.Date.AddDays(3);
        var dto = await handler.Handle(new CreateTournamentCommand(
            "Copa Futura",
            TournamentType.DirectPlayoffs,
            PlayoffFormat.SingleElimination,
            4, 1, null, SeriesFormat.Bo3, SeriesFormat.Bo5,
            EnableDraftMode: false,
            StartDateUtc: expectedStart), CancellationToken.None);

        Assert.Equal(expectedStart, dto.StartDateUtc);
        Assert.Null(dto.EndDateUtc);
    }

    [Fact]
    public void Tournament_ShouldRejectPastStartDateUtc_InDomainConstructor()
    {
        var ex = Assert.Throws<DomainException>(() => new Tournament(
            "Copa Passada",
            TournamentFormatConfig.Create(TournamentType.DirectPlayoffs, PlayoffFormat.SingleElimination, 4).Value!,
            SeriesConfig.Create(null, SeriesFormat.Bo3, SeriesFormat.Bo5).Value!,
            startDateUtc: DateTime.UtcNow.AddDays(-2)));

        Assert.Contains("data de início", ex.Message);
    }

    [Fact]
    public async Task GrandFinalResult_ShouldCrownChampionWithoutCompleting_AndAllowRollback()
    {
        var tournamentRepo = new InMemoryTournamentRepository();
        var matchRepo = new InMemoryMatchSeriesRepository();
        var progressionService = new BracketProgressionService(tournamentRepo, matchRepo);
        var walkoverHandler = new RecordWalkoverHandler(matchRepo, tournamentRepo, progressionService);

        var tournament = CreatePlayoffTournamentWithTeams();
        var teams = tournament.Teams.ToList();
        await tournamentRepo.AddAsync(tournament);

        var startHandler = new StartTournamentHandler(tournamentRepo, matchRepo);
        await startHandler.Handle(new StartTournamentCommand(tournament.Id), CancellationToken.None);

        var matches = (await matchRepo.GetByTournamentIdAsync(tournament.Id)).ToDictionary(m => m.SlotCode);
        await walkoverHandler.Handle(new RecordWalkoverCommand(matches["SF1"].Id, teams[0].Id), CancellationToken.None);
        await walkoverHandler.Handle(new RecordWalkoverCommand(matches["SF2"].Id, teams[2].Id), CancellationToken.None);

        var gf = (await matchRepo.GetByIdAsync(matches["GF"].Id))!;
        await walkoverHandler.Handle(new RecordWalkoverCommand(gf.Id, teams[0].Id), CancellationToken.None);

        var afterGf = (await tournamentRepo.GetByIdAsync(tournament.Id))!;
        Assert.Equal(TournamentStatus.Playoffs, afterGf.Status);
        Assert.Equal(teams[0].Id, afterGf.ChampionId);
        Assert.Equal(teams[0].Name, afterGf.ChampionName);
        Assert.Null(afterGf.EndDateUtc);

        // Admin corrige resultado da GF revertendo antes de finalizar manualmente
        await progressionService.RollbackBracketProgressionAsync((await matchRepo.GetByIdAsync(gf.Id))!);

        var afterRollback = (await tournamentRepo.GetByIdAsync(tournament.Id))!;
        Assert.Equal(TournamentStatus.Playoffs, afterRollback.Status);
        Assert.Null(afterRollback.ChampionId);
        Assert.Null(afterRollback.ChampionName);
        Assert.Null(afterRollback.EndDateUtc);
    }

    [Fact]
    public async Task CompleteTournamentHandler_ShouldTransitionToCompleted_SetEndDateUtc_AndNotify()
    {
        var tournamentRepo = new InMemoryTournamentRepository();
        var notifier = new RecordingNotifier();
        var tournament = CreatePlayoffTournamentWithTeams();
        var champion = tournament.Teams.First();

        tournament.Start();
        tournament.CrownChampion(champion.Id, champion.Name);
        await tournamentRepo.AddAsync(tournament);

        var handler = new CompleteTournamentHandler(tournamentRepo, notifier);
        var result = await handler.Handle(new CompleteTournamentCommand(tournament.Id), CancellationToken.None);

        Assert.Equal(nameof(TournamentStatus.Completed), result.Status);

        var completed = (await tournamentRepo.GetByIdAsync(tournament.Id))!;
        Assert.Equal(TournamentStatus.Completed, completed.Status);
        Assert.NotNull(completed.EndDateUtc);
        Assert.Single(notifier.WebhookEvents);
        Assert.Equal("TournamentCompleted", notifier.WebhookEvents[0].EventType);

        // Segunda chamada deve falhar
        await Assert.ThrowsAsync<DomainException>(() =>
            handler.Handle(new CompleteTournamentCommand(tournament.Id), CancellationToken.None));
    }

    [Fact]
    public async Task CompleteTournamentHandler_ShouldReject_WhenChampionNotDefined()
    {
        var tournamentRepo = new InMemoryTournamentRepository();
        var tournament = CreatePlayoffTournamentWithTeams();
        tournament.Start();
        await tournamentRepo.AddAsync(tournament);

        var handler = new CompleteTournamentHandler(tournamentRepo);
        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            handler.Handle(new CompleteTournamentCommand(tournament.Id), CancellationToken.None));

        Assert.Contains("campeão", ex.Message);
    }

    private sealed class RecordingNotifier : ITournamentRealtimeNotifier
    {
        public List<TournamentWebhookEventDto> WebhookEvents { get; } = [];

        public Task NotifyDraftStateSnapshotAsync(Guid tournamentId, DraftStateSnapshotDto snapshot, CancellationToken ct = default) =>
            Task.CompletedTask;

        public Task NotifySubstitutionStartedAsync(Guid tournamentId, SubstitutionStartedEventDto evt, CancellationToken ct = default) =>
            Task.CompletedTask;

        public Task NotifySubstitutionCanceledAsync(Guid tournamentId, SubstitutionCanceledEventDto evt, CancellationToken ct = default) =>
            Task.CompletedTask;

        public Task NotifyDraftCompletedAsync(Guid tournamentId, DraftCompletedEventDto evt, CancellationToken ct = default) =>
            Task.CompletedTask;

        public Task NotifyTournamentWebhookAsync(TournamentWebhookEventDto evt, CancellationToken ct = default)
        {
            WebhookEvents.Add(evt);
            return Task.CompletedTask;
        }
    }
}
