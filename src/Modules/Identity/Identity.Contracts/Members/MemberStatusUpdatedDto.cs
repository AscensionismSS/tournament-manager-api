namespace Identity.Contracts.Members;

/// <summary>
/// Contrato enxuto (Context-Specific DTO) retornado exclusivamente ao alterar o status de ativação de um membro.
/// </summary>
public record MemberStatusUpdatedDto(
    Guid UserId,
    bool IsActive,
    string? StatusReason
);
