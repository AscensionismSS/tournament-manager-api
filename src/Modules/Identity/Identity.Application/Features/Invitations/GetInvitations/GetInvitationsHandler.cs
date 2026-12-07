using Identity.Application.Common.Interfaces;
using Identity.Application.Common.Security;
using Identity.Contracts.Invitations;
using Identity.Domain.Enums;
using Identity.Domain.Repositories;
using MediatR;

namespace Identity.Application.Features.Invitations.GetInvitations;

public class GetInvitationsHandler : IRequestHandler<GetInvitationsQuery, IReadOnlyList<InvitationDto>>
{
    private readonly IInvitationRepository _invitationRepository;
    private readonly ICurrentUserService _currentUserService;
    private readonly IUserRepository? _userRepository;
    private readonly IRootOwnerService? _rootOwnerService;

    public GetInvitationsHandler(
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

    public async Task<IReadOnlyList<InvitationDto>> Handle(GetInvitationsQuery request, CancellationToken cancellationToken)
    {
        if (!_currentUserService.IsAuthenticated ||
            !_currentUserService.UserId.HasValue ||
            !_currentUserService.IsTournamentAdmin)
        {
            return [];
        }

        var invitations = await _invitationRepository.GetAllAsync(cancellationToken);

        IEnumerable<Identity.Domain.Entities.Invitation> filtered = invitations;

        if (!_currentUserService.IsSuperAdmin)
        {
            filtered = filtered.Where(i => i.TargetRole == UserRole.User);
        }
        else
        {
            bool isRootOwner = false;
            if (_userRepository is not null && _rootOwnerService is not null)
            {
                var caller = await _userRepository.GetByIdAsync(_currentUserService.UserId.Value, cancellationToken);
                isRootOwner = _rootOwnerService.HasRootOwnerAuthority(caller);
            }

            if (!isRootOwner)
            {
                filtered = filtered.Where(i => i.TargetRole != UserRole.SuperAdmin);
            }
        }

        return filtered.Select(i => i.ToDto()).ToList();
    }
}
