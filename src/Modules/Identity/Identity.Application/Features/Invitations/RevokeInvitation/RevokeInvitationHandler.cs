using BuildingBlocks.Domain;
using Identity.Application.Common.Interfaces;
using Identity.Application.Common.Security;
using Identity.Contracts.Invitations;
using Identity.Domain.Enums;
using Identity.Domain.Repositories;
using MediatR;

namespace Identity.Application.Features.Invitations.RevokeInvitation;

public class RevokeInvitationHandler : IRequestHandler<RevokeInvitationCommand, Result<InvitationRevokedDto>>
{
    private readonly IInvitationRepository _invitationRepository;
    private readonly ICurrentUserService _currentUserService;
    private readonly IUserRepository? _userRepository;
    private readonly IRootOwnerService? _rootOwnerService;

    public RevokeInvitationHandler(
        IInvitationRepository invitationRepository,
        ICurrentUserService currentUserService,
        IUserRepository? userRepository = null,
        IRootOwnerService? rootOwnerService = null)
    {
        _invitationRepository = invitationRepository;
        _currentUserService = currentUserService;
        _userRepository = userRepository;
        _rootOwnerService = rootOwnerService;
    }

    public async Task<Result<InvitationRevokedDto>> Handle(RevokeInvitationCommand request, CancellationToken cancellationToken)
    {
        if (!_currentUserService.IsAuthenticated || !_currentUserService.UserId.HasValue)
        {
            return Result.Failure<InvitationRevokedDto>("Usuário não autenticado.");
        }

        if (!_currentUserService.IsTournamentAdmin)
        {
            return Result.Failure<InvitationRevokedDto>("Apenas administradores podem desativar convites.");
        }

        var invitation = await _invitationRepository.GetByIdAsync(request.InvitationId, cancellationToken);
        if (invitation is null)
        {
            return Result.Failure<InvitationRevokedDto>("Convite não encontrado.");
        }

        if (invitation.TargetRole == UserRole.TournamentAdmin && !_currentUserService.IsSuperAdmin)
        {
            return Result.Failure<InvitationRevokedDto>("Apenas o SuperAdmin pode desativar convites de TournamentAdmin.");
        }

        if (invitation.TargetRole == UserRole.SuperAdmin)
        {
            if (!_currentUserService.IsSuperAdmin || _userRepository is null || _rootOwnerService is null)
            {
                return Result.Failure<InvitationRevokedDto>("Apenas o proprietário raiz (AdminSeed) pode desativar convites de SuperAdmin.");
            }

            var callerUser = await _userRepository.GetByIdAsync(_currentUserService.UserId.Value, cancellationToken);
            if (!_rootOwnerService.HasRootOwnerAuthority(callerUser))
            {
                return Result.Failure<InvitationRevokedDto>("Apenas o proprietário raiz (AdminSeed) pode desativar convites de SuperAdmin.");
            }
        }

        try
        {
            invitation.Revoke();
        }
        catch (DomainException ex)
        {
            return Result.Failure<InvitationRevokedDto>(ex.Message);
        }

        await _invitationRepository.UpdateAsync(invitation, cancellationToken);

        return Result.Success(invitation.ToRevokedDto());
    }
}
