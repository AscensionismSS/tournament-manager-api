namespace Tournaments.Contracts.Tournaments;

/// <summary>
/// Contrato enxuto (Context-Specific DTO) retornado por transições de fase/inscrição do torneio.
/// </summary>
public record TournamentStatusUpdatedDto(
    Guid TournamentId,
    string Status,
    int Version,
    DateTime LastUpdatedAtUtc
);
