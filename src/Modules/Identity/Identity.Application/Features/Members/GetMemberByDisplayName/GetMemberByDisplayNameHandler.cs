using BuildingBlocks.Domain;
using Identity.Application.Common.Interfaces;
using Identity.Contracts.Members;
using Identity.Domain.Repositories;
using MediatR;

namespace Identity.Application.Features.Members.GetMemberByDisplayName;

public class GetMemberByDisplayNameHandler : IRequestHandler<GetMemberByDisplayNameQuery, Result<MemberDto>>
{
    private readonly IUserRepository _userRepository;
    private readonly ICurrentUserService? _currentUserService;
    private readonly IRootOwnerService? _rootOwnerService;

    public GetMemberByDisplayNameHandler(
        IUserRepository userRepository,
        ICurrentUserService? currentUserService = null,
        IRootOwnerService? rootOwnerService = null)
    {
        _userRepository = userRepository;
        _currentUserService = currentUserService;
        _rootOwnerService = rootOwnerService;
    }

    public async Task<Result<MemberDto>> Handle(
        GetMemberByDisplayNameQuery request,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.DisplayName))
        {
            return Result.Failure<MemberDto>("Membro não encontrado.");
        }

        var user = await _userRepository.GetByDisplayNameAsync(request.DisplayName, cancellationToken);
        if (user is null)
        {
            return Result.Failure<MemberDto>("Membro não encontrado.");
        }

        bool isAdminCaller = _currentUserService?.IsTournamentAdmin == true || _currentUserService?.IsSuperAdmin == true;
        bool isSelf = _currentUserService?.IsAuthenticated == true && _currentUserService.UserId == user.Id;

        if (!user.IsActive && !isAdminCaller && !isSelf)
        {
            return Result.Failure<MemberDto>("Membro não encontrado.");
        }

        return Result.Success(user.ToMemberDto(
            includeSensitiveData: isAdminCaller || isSelf,
            isRootOwner: (isAdminCaller || isSelf) && _rootOwnerService?.IsRootOwner(user) == true));
    }
}
