namespace Tournaments.Contracts.Matches;

public record PendingReplaySubmissionDto(
    Guid Id,
    Guid TournamentId,
    string TournamentName,
    Guid MatchSeriesId,
    string SlotCode,
    string? TeamAName,
    string? TeamBName,
    int GameNumber,
    long DotaMatchId,
    Guid WinnerTeamId,
    string WinnerTeamName,
    long DurationSeconds,
    int TeamAKills,
    int TeamBKills,
    Guid SubmittedByUserId,
    DateTime SubmittedAtUtc,
    string Status,
    Guid? ReviewedByUserId,
    DateTime? ReviewedAtUtc,
    string? RejectionReason
);

public record RejectPendingSubmissionRequest(string? Reason = null);
