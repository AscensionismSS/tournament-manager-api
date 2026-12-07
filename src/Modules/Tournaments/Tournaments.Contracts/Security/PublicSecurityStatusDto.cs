namespace Tournaments.Contracts.Security;

/// <summary>
/// Contrato público (Context-Specific DTO) para consulta anônima e broadcast SignalR das travas efetivas do sistema.
/// Não expõe metadados de auditoria (UpdatedBy/UpdatedAtUtc) nem flags internos redundantes.
/// </summary>
public record PublicSecurityStatusDto(
    bool MaintenanceMode,
    string? Message,
    bool IsResultSubmissionLocked,
    bool IsTournamentRegistrationLocked,
    bool IsTournamentCreationLocked,
    bool IsDraftPicksLocked
);
