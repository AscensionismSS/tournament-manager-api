using BuildingBlocks.Domain;

namespace Identity.Domain.Entities;

public class RefreshToken : AggregateRoot<Guid>
{
    public Guid UserId { get; private set; }
    public Guid FamilyId { get; private set; }
    public string TokenHash { get; private set; } = string.Empty;
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime ExpiresAtUtc { get; private set; }
    public DateTime? RevokedAtUtc { get; private set; }
    public string? RevocationReason { get; private set; }
    public string? ReplacedByTokenHash { get; private set; }

    protected RefreshToken() { }

    private RefreshToken(
        Guid id,
        Guid userId,
        Guid familyId,
        string tokenHash,
        DateTime createdAtUtc,
        DateTime expiresAtUtc)
    {
        Id = id;
        UserId = userId;
        FamilyId = familyId;
        TokenHash = tokenHash;
        CreatedAtUtc = createdAtUtc;
        ExpiresAtUtc = expiresAtUtc;
    }

    public static RefreshToken Create(
        Guid userId,
        string tokenHash,
        DateTime expiresAtUtc,
        Guid? familyId = null,
        DateTime? createdAtUtc = null)
    {
        if (userId == Guid.Empty)
            throw new DomainException("UserId é obrigatório para criar um refresh token.");

        if (string.IsNullOrWhiteSpace(tokenHash))
            throw new DomainException("O hash do refresh token é obrigatório.");

        var effectiveCreatedAt = createdAtUtc ?? DateTime.UtcNow;
        if (expiresAtUtc <= effectiveCreatedAt)
            throw new DomainException("A data de expiração do refresh token deve ser posterior à criação.");

        var effectiveFamilyId = familyId.HasValue && familyId.Value != Guid.Empty
            ? familyId.Value
            : Guid.NewGuid();

        return new RefreshToken(
            Guid.NewGuid(),
            userId,
            effectiveFamilyId,
            tokenHash.Trim(),
            effectiveCreatedAt,
            expiresAtUtc);
    }

    public bool IsExpired(DateTime utcNow) => utcNow >= ExpiresAtUtc;

    public bool IsRevoked => RevokedAtUtc.HasValue;

    public bool IsActive(DateTime utcNow) => !IsRevoked && !IsExpired(utcNow);

    public bool WasRotated => !string.IsNullOrWhiteSpace(ReplacedByTokenHash);

    public void Rotate(string replacedByTokenHash, DateTime utcNow)
    {
        if (string.IsNullOrWhiteSpace(replacedByTokenHash))
            throw new DomainException("O hash do token substituto é obrigatório para rotação.");

        if (IsRevoked)
            return;

        RevokedAtUtc = utcNow;
        ReplacedByTokenHash = replacedByTokenHash.Trim();
        RevocationReason = "Rotated";
    }

    public void Revoke(DateTime utcNow, string reason)
    {
        if (IsRevoked)
            return;

        RevokedAtUtc = utcNow;
        RevocationReason = string.IsNullOrWhiteSpace(reason) ? "Revoked" : reason.Trim();
    }
}
