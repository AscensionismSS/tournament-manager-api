namespace Tournaments.Contracts.Matches;

/// <summary>
/// Contrato enxuto (Context-Specific DTO) para listagem de séries de um torneio (GET /api/v1/tournaments/{id}/matches).
/// </summary>
public record MatchSeriesSummaryDto(
    Guid Id,
    Guid TournamentId,
    string SlotCode,
    string Format,
    string Status,
    Guid? TeamAId,
    string? TeamAName,
    int ScoreTeamA,
    Guid? TeamBId,
    string? TeamBName,
    int ScoreTeamB,
    Guid? WinnerTeamId,
    Guid? LoserTeamId,
    IReadOnlyList<MatchGameSummaryDto> Games,
    int Round = 1,
    bool HasPendingSubmission = false
);
