using Identity.Application.Common.Security;
using Identity.Contracts.Invitations;
using Identity.Domain.Entities;

namespace Identity.Application.Features.Invitations;

public static class InvitationMapper
{
    public static InvitationDto ToDto(this Invitation invitation) => new(
        invitation.Id,
        invitation.Code,
        EmailMasker.Mask(invitation.Email),
        invitation.TargetRole.ToString(),
        invitation.CreatedByUserId,
        invitation.CreatedAtUtc,
        invitation.ExpiresAtUtc,
        invitation.IsUsed,
        invitation.UsedAtUtc,
        invitation.IsRevoked,
        invitation.RevokedAtUtc,
        invitation.ValidHours
    );

    public static InvitationRevokedDto ToRevokedDto(this Invitation invitation) => new(
        invitation.Id,
        invitation.IsRevoked,
        invitation.RevokedAtUtc
    );
}
