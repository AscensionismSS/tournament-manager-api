namespace Tournaments.Contracts.Matches;

public record UploadMatchReplayResult(
    long DotaMatchId,
    Guid WinnerTeamId,
    string WinnerTeamName,
    int GameNumber,
    long DurationSeconds,
    int ScoreTeamA,
    int ScoreTeamB,
    string Status,
    string Message,
    bool IsPendingApproval = false,
    Guid? PendingSubmissionId = null
);
