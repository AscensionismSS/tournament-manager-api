namespace Identity.Contracts.Auth;

public record RecoveryActionResponseDto(string Message);

public record RecoveredLoginDto(string Login, string Email);

public record RecoveryRequestAdminDto(
    Guid Id,
    Guid UserId,
    string Email,
    string? DisplayName,
    string Type,
    DateTime CreatedAtUtc,
    DateTime ExpiresAtUtc,
    bool IsUsed,
    DateTime? UsedAtUtc,
    string? AvatarUrl = null,
    string? SteamId = null,
    string? PersonaName = null
);
