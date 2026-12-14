using BuildingBlocks.Domain;
using Identity.Application.Common.Interfaces;
using Identity.Contracts.Members;
using Identity.Domain.Repositories;
using MediatR;

namespace Identity.Application.Features.Members.UpdateMemberStatus;

public class UpdateMemberStatusHandler : IRequestHandler<UpdateMemberStatusCommand, Result<MemberStatusUpdatedDto>>
{
    private readonly IUserRepository _userRepository;
    private readonly ICurrentUserService _currentUserService;
    private readonly IUserAuthStateCache? _authStateCache;
    private readonly IRootOwnerService? _rootOwnerService;
    private readonly IUserRealtimeNotifier? _userRealtimeNotifier;
    private readonly IRefreshTokenRepository? _refreshTokenRepository;

    public UpdateMemberStatusHandler(
        IUserRepository userRepository,
        ICurrentUserService currentUserService,
        IUserAuthStateCache? authStateCache = null,
        IRootOwnerService? rootOwnerService = null,
        IUserRealtimeNotifier? userRealtimeNotifier = null,
        IRefreshTokenRepository? refreshTokenRepository = null)
    {
        _userRepository = userRepository;
        _currentUserService = currentUserService;
        _authStateCache = authStateCache;
        _rootOwnerService = rootOwnerService;
        _userRealtimeNotifier = userRealtimeNotifier;
        _refreshTokenRepository = refreshTokenRepository;
    }

    public async Task<Result<MemberStatusUpdatedDto>> Handle(UpdateMemberStatusCommand request, CancellationToken cancellationToken)
    {
        if (!_currentUserService.IsAuthenticated || !_currentUserService.UserId.HasValue)
        {
            return Result.Failure<MemberStatusUpdatedDto>("Usuário não autenticado.");
        }

        var adminUser = await _userRepository.GetByIdAsync(_currentUserService.UserId.Value, cancellationToken);
        if (adminUser is null)
        {
            return Result.Failure<MemberStatusUpdatedDto>("Administrador solicitante não encontrado.");
        }

        if (!adminUser.IsActive)
        {
            return Result.Failure<MemberStatusUpdatedDto>("Sua conta está desativada.");
        }

        var targetUser = await _userRepository.GetByIdAsync(request.UserId, cancellationToken);
        if (targetUser is null)
        {
            return Result.Failure<MemberStatusUpdatedDto>("Membro não encontrado.");
        }

        try
        {
            bool isTargetRootOwner = _rootOwnerService?.IsRootOwner(targetUser) == true;
            targetUser.SetActive(request.IsActive, request.Reason, adminUser, isTargetRootOwner);
            await _userRepository.UpdateAsync(targetUser, cancellationToken);
            _authStateCache?.Invalidate(targetUser.Id);
            if (!targetUser.IsActive)
            {
                if (_refreshTokenRepository is not null)
                {
                    await _refreshTokenRepository.RevokeAllForUserAsync(targetUser.Id, DateTime.UtcNow, "AccountDeactivated", cancellationToken);
                }

                if (_userRealtimeNotifier is not null)
                {
                    await _userRealtimeNotifier.DisconnectUserAsync(targetUser.Id, cancellationToken);
                }
            }

            return Result.Success(new MemberStatusUpdatedDto(
                UserId: targetUser.Id,
                IsActive: targetUser.IsActive,
                StatusReason: targetUser.StatusReason
            ));
        }
        catch (DomainException ex)
        {
            return Result.Failure<MemberStatusUpdatedDto>(ex.Message);
        }
    }
}
