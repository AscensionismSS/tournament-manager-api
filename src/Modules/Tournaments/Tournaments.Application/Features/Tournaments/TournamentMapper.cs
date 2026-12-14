using Tournaments.Application.Features.Draft;
using Tournaments.Contracts.Tournaments;
using Tournaments.Domain.Entities;
using Tournaments.Domain.Enums;
using Tournaments.Domain.ValueObjects;

namespace Tournaments.Application.Features.Tournaments;

public static class TournamentMapper
{
    public static TournamentDto ToDto(
        this Tournament tournament,
        int? registeredPlayerCount = null,
        IReadOnlyList<TournamentRegisteredPlayerDto>? draftPlayerPool = null,
        DraftSession? draftSession = null)
    {
        var slots = tournament.GetOrBuildBracketSlots();
        int? minRequired = tournament.DraftSessionId.HasValue ? tournament.FormatConfig.TeamCount * 5 : null;
        bool? canStartDraft = tournament.DraftSessionId.HasValue
            ? (tournament.Status == TournamentStatus.RegistrationOpen || tournament.Status == TournamentStatus.Draft)
              && registeredPlayerCount.HasValue
              && registeredPlayerCount.Value >= (minRequired ?? 0)
            : null;
        bool canStartTournament = (tournament.Status == TournamentStatus.Drafting || tournament.Status == TournamentStatus.Draft) && tournament.Teams.Count == tournament.FormatConfig.TeamCount;

        return new TournamentDto(
            tournament.Id,
            tournament.Name,
            tournament.BannerUrl,
            tournament.Status.ToString(),
            tournament.FormatConfig.TeamCount,
            tournament.FormatConfig.GroupCount,
            tournament.FormatConfig.Type.ToString(),
            tournament.FormatConfig.PlayoffFormat.ToString(),
            tournament.SeriesConfig.GroupStageFormat?.ToString(),
            tournament.SeriesConfig.PlayoffFormat.ToString(),
            tournament.SeriesConfig.GrandFinalFormat.ToString(),
            tournament.DraftSessionId,
            tournament.ChampionId,
            tournament.ChampionName,
            tournament.CreatedAtUtc,
            tournament.Teams.Select(t => MapTeamDto(t, draftSession)).ToList(),
            slots.Select(s => new BracketSlotDto(
                s.Code,
                s.Stage.ToString(),
                s.Round,
                s.TeamASource,
                s.TeamBSource,
                s.WinnerTargetSlotCode,
                s.LoserTargetSlotCode,
                s.Stage == BracketStage.GrandFinal
                    ? tournament.SeriesConfig.GrandFinalFormat.ToString()
                    : tournament.SeriesConfig.PlayoffFormat.ToString()
            )).ToList(),
            tournament.Version,
            tournament.LastUpdatedAtUtc,
            registeredPlayerCount,
            draftPlayerPool,
            minRequired,
            canStartDraft,
            canStartTournament,
            tournament.IsResultSubmissionLocked,
            tournament.ResultLockReason,
            tournament.ResultLockedAtUtc,
            tournament.StartDateUtc,
            tournament.EndDateUtc
        );
    }

    private static TournamentTeamDto MapTeamDto(TournamentTeam team, DraftSession? draftSession)
    {
        var draftTeam = draftSession?.Teams.FirstOrDefault(dt => dt.Id == team.Id)
            ?? draftSession?.Teams.FirstOrDefault(dt => string.Equals(dt.Name, team.Name, StringComparison.OrdinalIgnoreCase));

        if (draftTeam is null)
            return new TournamentTeamDto(team.Id, team.Name);

        return new TournamentTeamDto(
            team.Id,
            team.Name,
            draftTeam.CaptainId,
            draftTeam.Starters.Select(p => p.ToDto()).ToList(),
            draftTeam.Reserves.Select(p => p.ToDto()).ToList());
    }

    public static TournamentSummaryDto ToSummaryDto(
        this Tournament tournament,
        int? registeredPlayerCount = null)
    {
        int? minRequired = tournament.DraftSessionId.HasValue ? tournament.FormatConfig.TeamCount * 5 : null;

        return new TournamentSummaryDto(
            tournament.Id,
            tournament.Name,
            tournament.BannerUrl,
            tournament.Status.ToString(),
            tournament.FormatConfig.TeamCount,
            tournament.FormatConfig.GroupCount,
            tournament.FormatConfig.Type.ToString(),
            tournament.FormatConfig.PlayoffFormat.ToString(),
            tournament.DraftSessionId,
            tournament.ChampionId,
            tournament.ChampionName,
            tournament.CreatedAtUtc,
            tournament.Teams.Count,
            registeredPlayerCount,
            minRequired,
            tournament.IsResultSubmissionLocked,
            tournament.StartDateUtc,
            tournament.EndDateUtc
        );
    }

    public static TournamentStatusUpdatedDto ToStatusUpdatedDto(this Tournament tournament) =>
        new(
            tournament.Id,
            tournament.Status.ToString(),
            tournament.Version,
            tournament.LastUpdatedAtUtc
        );

    public static TournamentResultLockDto ToResultLockDto(this Tournament tournament) =>
        new(
            tournament.Id,
            tournament.IsResultSubmissionLocked,
            tournament.ResultLockReason,
            tournament.ResultLockedAtUtc,
            tournament.Version,
            tournament.LastUpdatedAtUtc
        );
}
