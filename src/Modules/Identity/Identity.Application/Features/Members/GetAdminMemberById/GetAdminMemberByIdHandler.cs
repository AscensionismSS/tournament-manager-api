using BuildingBlocks.Domain;
using Identity.Application.Common.Interfaces;
using Identity.Contracts.Members;
using Identity.Domain.Repositories;
using MediatR;

namespace Identity.Application.Features.Members.GetAdminMemberById;

public class GetAdminMemberByIdHandler : IRequestHandler<GetAdminMemberByIdQuery, Result<AdminMemberDto>>
{
    private readonly IUserRepository _userRepository;
    private readonly IRootOwnerService? _rootOwnerService;

    public GetAdminMemberByIdHandler(
        IUserRepository userRepository,
        IRootOwnerService? rootOwnerService = null)
    {
        _userRepository = userRepository;
        _rootOwnerService = rootOwnerService;
    }

    public async Task<Result<AdminMemberDto>> Handle(
        GetAdminMemberByIdQuery request,
        CancellationToken cancellationToken)
    {
        var user = await _userRepository.GetByIdAsync(request.UserId, cancellationToken);
        if (user is null)
        {
            return Result.Failure<AdminMemberDto>("Membro não encontrado.");
        }

        return Result.Success(user.ToAdminMemberDto(
            isRootOwner: _rootOwnerService?.IsRootOwner(user) == true,
            maskEmail: true));
    }
}
