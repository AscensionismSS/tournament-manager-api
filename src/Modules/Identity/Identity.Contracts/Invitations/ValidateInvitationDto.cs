namespace Identity.Contracts.Invitations;

public record ValidateInvitationDto(
    bool IsValid,
    string? TargetRole = null,
    string? ErrorMessage = null
);
