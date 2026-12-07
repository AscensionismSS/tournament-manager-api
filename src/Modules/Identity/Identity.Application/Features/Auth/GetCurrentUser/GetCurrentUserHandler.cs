using BuildingBlocks.Domain;
using Identity.Application.Common.Interfaces;
using Identity.Contracts.Auth;
using Identity.Domain.Repositories;
using MediatR;

namespace Identity.Application.Features.Auth.GetCurrentUser;

public record GetCurrentUserQuery : IRequest<Result<CurrentUserProfileDto>>;

public class GetCurrentUserHandler : IRequestHandler<GetCurrentUserQuery, Result<CurrentUserProfileDto>>
{
    private readonly IUserRepository _userRepository;
    private readonly ICurrentUserService _currentUserService;
    private readonly IRootOwnerService? _rootOwnerService;

    public GetCurrentUserHandler(
        IUserRepository userRepository,
        ICurrentUserService currentUserService,
        IRootOwnerService? rootOwnerService = null)
    {
        _userRepository = userRepository;
        _currentUserService = currentUserService;
        _rootOwnerService = rootOwnerService;
    }

    public async Task<Result<CurrentUserProfileDto>> Handle(GetCurrentUserQuery request, CancellationToken cancellationToken)
    {
        if (!_currentUserService.IsAuthenticated || !_currentUserService.UserId.HasValue)
        {
            return Result.Failure<CurrentUserProfileDto>("Usuário não autenticado.");
        }

        var user = await _userRepository.GetByIdAsync(_currentUserService.UserId.Value, cancellationToken);
        if (user is null)
        {
            return Result.Failure<CurrentUserProfileDto>("Usuário não encontrado.");
        }

        if (!user.IsActive)
        {
            return Result.Failure<CurrentUserProfileDto>("Sua conta está desativada.");
        }

        return Result.Success(user.ToCurrentUserProfileDto(isRootOwner: _rootOwnerService?.HasRootOwnerAuthority(user) == true));
    }
}
