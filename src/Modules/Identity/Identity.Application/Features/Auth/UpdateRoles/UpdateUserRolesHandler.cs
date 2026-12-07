using BuildingBlocks.Domain;
using Identity.Application.Common.Interfaces;
using Identity.Contracts.Auth;
using Identity.Domain.Repositories;
using MediatR;

namespace Identity.Application.Features.Auth.UpdateRoles;

public class UpdateUserRolesHandler : IRequestHandler<UpdateUserRolesCommand, Result<UserRolesDto>>
{
    private readonly IUserRepository _userRepository;
    private readonly ICurrentUserService _currentUserService;

    public UpdateUserRolesHandler(
        IUserRepository userRepository,
        ICurrentUserService currentUserService,
        IRootOwnerService? rootOwnerService = null)
    {
        _userRepository = userRepository;
        _currentUserService = currentUserService;
        _ = rootOwnerService;
    }

    public async Task<Result<UserRolesDto>> Handle(UpdateUserRolesCommand request, CancellationToken cancellationToken)
    {
        if (!_currentUserService.IsAuthenticated || !_currentUserService.UserId.HasValue)
        {
            return Result.Failure<UserRolesDto>("Usuário não autenticado.");
        }

        var user = await _userRepository.GetByIdAsync(_currentUserService.UserId.Value, cancellationToken);
        if (user is null)
        {
            return Result.Failure<UserRolesDto>("Usuário não encontrado.");
        }

        if (!user.IsActive)
        {
            return Result.Failure<UserRolesDto>("Sua conta está desativada.");
        }

        try
        {
            user.SetRoles(request.Roles, request.PreferredRole);
        }
        catch (DomainException ex)
        {
            return Result.Failure<UserRolesDto>(ex.Message);
        }

        await _userRepository.UpdateAsync(user, cancellationToken);

        return Result.Success(user.ToUserRolesDto());
    }
}
