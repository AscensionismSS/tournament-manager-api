using BuildingBlocks.Domain;
using Identity.Application.Common.Interfaces;
using Identity.Contracts.Auth;
using Identity.Domain.Repositories;
using MediatR;

namespace Identity.Application.Features.Auth.UnlockSteam;

public class UnlockSteamHandler : IRequestHandler<UnlockSteamCommand, Result<SteamLinkStatusDto>>
{
    private readonly IUserRepository _userRepository;
    private readonly ICurrentUserService _currentUserService;
    private readonly IUserRealtimeNotifier? _userRealtimeNotifier;
    private readonly IRootOwnerService? _rootOwnerService;

    public UnlockSteamHandler(
        IUserRepository userRepository,
        ICurrentUserService currentUserService,
        IUserRealtimeNotifier? userRealtimeNotifier = null,
        IRootOwnerService? rootOwnerService = null)
    {
        _userRepository = userRepository;
        _currentUserService = currentUserService;
        _userRealtimeNotifier = userRealtimeNotifier;
        _rootOwnerService = rootOwnerService;
    }

    public async Task<Result<SteamLinkStatusDto>> Handle(UnlockSteamCommand request, CancellationToken cancellationToken)
    {
        if (!_currentUserService.IsAuthenticated || !_currentUserService.IsSuperAdmin || !_currentUserService.UserId.HasValue)
        {
            return Result.Failure<SteamLinkStatusDto>("Apenas o SuperAdmin pode desbloquear contas Steam.");
        }

        var adminUser = await _userRepository.GetByIdAsync(_currentUserService.UserId.Value, cancellationToken);
        if (adminUser is null)
        {
            return Result.Failure<SteamLinkStatusDto>("Usuário administrador não encontrado.");
        }

        if (!adminUser.IsActive)
        {
            return Result.Failure<SteamLinkStatusDto>("Sua conta está desativada.");
        }

        var targetUser = await _userRepository.GetByIdAsync(request.TargetUserId, cancellationToken);
        if (targetUser is null)
        {
            return Result.Failure<SteamLinkStatusDto>("Usuário alvo não encontrado.");
        }

        bool isTargetRootOwner = _rootOwnerService?.IsRootOwner(targetUser) == true;

        try
        {
            targetUser.UnlockSteam(adminUser, isTargetRootOwner);
        }
        catch (DomainException ex)
        {
            return Result.Failure<SteamLinkStatusDto>(ex.Message);
        }

        await _userRepository.UpdateAsync(targetUser, cancellationToken);

        if (_userRealtimeNotifier is not null)
        {
            await _userRealtimeNotifier.NotifySteamUnlockedAsync(
                targetUser.Id,
                targetUser.ToSteamUnlockedEventDto(),
                cancellationToken);
        }

        return Result.Success(targetUser.ToSteamLinkStatusDto());
    }
}
