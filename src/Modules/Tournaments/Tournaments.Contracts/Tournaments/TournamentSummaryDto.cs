namespace Tournaments.Contracts.Tournaments;

/// <summary>
/// Contrato enxuto (Context-Specific DTO) para listagem e cards de torneios (GET /api/v1/tournaments).
/// Não inclui listas pesadas como Teams[], BracketSlots[] ou DraftPlayerPool[].
/// </summary>
public record TournamentSummaryDto(
    Guid Id,
    string Name,
    string? BannerUrl,
    string Status,
    int TeamCount,
    int GroupCount,
    string FormatType,
    string PlayoffFormat,
    Guid? DraftSessionId,
    Guid? ChampionId,
    string? ChampionName,
    DateTime CreatedAtUtc,
    int RegisteredTeamCount,
    int? RegisteredPlayerCount = null,
    int? MinRequiredPlayers = null,
    bool IsResultSubmissionLocked = false,
    DateTime? StartDateUtc = null,
    DateTime? EndDateUtc = null
);
