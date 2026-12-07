namespace Tournaments.Contracts.Tournaments;

/// <summary>
/// Contrato enxuto (Context-Specific DTO) retornado ao travar ou destravar o envio de resultados de um torneio.
/// </summary>
public record TournamentResultLockDto(
    Guid TournamentId,
    bool IsResultSubmissionLocked,
    string? ResultLockReason,
    DateTime? ResultLockedAtUtc,
    int Version,
    DateTime LastUpdatedAtUtc
);
