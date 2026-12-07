using BuildingBlocks.Domain;
using Identity.Application.Common.Interfaces;
using Identity.Application.Features.Auth;
using Identity.Contracts.Auth;
using Identity.Domain.Enums;
using Identity.Domain.Repositories;
using MediatR;

namespace Identity.Application.Features.Auth.AdminClearTwitchChannel;

public class AdminClearTwitchChannelHandler : IRequestHandler<AdminClearTwitchChannelCommand, Result<TwitchLinkStatusDto>>
{
    private readonly IUserRepository _userRepository;
    private readonly ICurrentUserService _currentUserService;
    private readonly IRootOwnerService? _rootOwnerService;

    public AdminClearTwitchChannelHandler(
        IUserRepository userRepository,
        ICurrentUserService currentUserService,
        IRootOwnerService? rootOwnerService = null)
    {
        _userRepository = userRepository;
        _currentUserService = currentUserService;
        _rootOwnerService = rootOwnerService;
    }

    public async Task<Result<TwitchLinkStatusDto>> Handle(AdminClearTwitchChannelCommand request, CancellationToken ct)
    {
        if (!_currentUserService.IsAuthenticated || !_currentUserService.UserId.HasValue)
        {
            return Result<TwitchLinkStatusDto>.Failure("Usuário não autenticado.");
        }

        var callerUser = await _userRepository.GetByIdAsync(_currentUserService.UserId.Value, ct);
        if (callerUser is null || !callerUser.IsActive)
        {
            return Result<TwitchLinkStatusDto>.Failure("Sua conta não está ativa ou não foi encontrada.");
        }

        if (callerUser.Role != UserRole.SuperAdmin && callerUser.Role != UserRole.TournamentAdmin)
        {
            return Result<TwitchLinkStatusDto>.Failure("Apenas administradores podem remover canais da Twitch de outros usuários.");
        }

        var user = await _userRepository.GetByIdAsync(request.TargetUserId, ct);
        if (user is null)
        {
            return Result<TwitchLinkStatusDto>.Failure("Usuário não encontrado.");
        }

        bool isTargetRootOwner = _rootOwnerService?.IsRootOwner(user) == true;
        bool isCallerRootOwner = _rootOwnerService?.HasRootOwnerAuthority(callerUser) == true;

        if (isTargetRootOwner && !isCallerRootOwner)
        {
            return Result<TwitchLinkStatusDto>.Failure("O canal da Twitch do proprietário raiz (AdminSeed) não pode ser removido por outro administrador.");
        }

        if (user.Role == UserRole.SuperAdmin && callerUser.Role != UserRole.SuperAdmin)
        {
            return Result<TwitchLinkStatusDto>.Failure("Apenas outro SuperAdmin pode remover o canal da Twitch de um SuperAdmin.");
        }

        user.ClearTwitchChannel();
        await _userRepository.UpdateAsync(user, ct);

        return Result<TwitchLinkStatusDto>.Success(user.ToTwitchLinkStatusDto());
    }
}
