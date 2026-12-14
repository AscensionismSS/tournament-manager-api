using BuildingBlocks.Domain;
using Identity.Application.Common.Interfaces;
using Identity.Contracts.Auth;
using Identity.Domain.Repositories;
using MediatR;

namespace Identity.Application.Features.Auth.Logout;

public class LogoutHandler : IRequestHandler<LogoutCommand, Result<LogoutResponseDto>>
{
    private readonly ICurrentUserService _currentUserService;
    private readonly IUserRepository _userRepository;
    private readonly IRefreshTokenRepository _refreshTokenRepository;
    private readonly IRefreshTokenGenerator _refreshTokenGenerator;
    private readonly IUserAuthStateCache? _authStateCache;
    private readonly IUserRealtimeNotifier? _userRealtimeNotifier;

    public LogoutHandler(
        ICurrentUserService currentUserService,
        IUserRepository userRepository,
        IRefreshTokenRepository refreshTokenRepository,
        IRefreshTokenGenerator refreshTokenGenerator,
        IUserAuthStateCache? authStateCache = null,
        IUserRealtimeNotifier? userRealtimeNotifier = null)
    {
        _currentUserService = currentUserService;
        _userRepository = userRepository;
        _refreshTokenRepository = refreshTokenRepository;
        _refreshTokenGenerator = refreshTokenGenerator;
        _authStateCache = authStateCache;
        _userRealtimeNotifier = userRealtimeNotifier;
    }

    public async Task<Result<LogoutResponseDto>> Handle(LogoutCommand request, CancellationToken cancellationToken)
    {
        if (!_currentUserService.IsAuthenticated || !_currentUserService.UserId.HasValue)
        {
            return Result.Failure<LogoutResponseDto>("Usuário não autenticado.");
        }

        var userId = _currentUserService.UserId.Value;
        var utcNow = DateTime.UtcNow;

        if (request.RevokeAllSessions)
        {
            var user = await _userRepository.GetByIdAsync(userId, cancellationToken);
            if (user is null)
            {
                return Result.Failure<LogoutResponseDto>("Usuário não encontrado.");
            }

            user.RevokeAllSessions(utcNow);
            await _userRepository.UpdateAsync(user, cancellationToken);
            await _refreshTokenRepository.RevokeAllForUserAsync(userId, utcNow, "LogoutAll", cancellationToken);

            _authStateCache?.Invalidate(userId);
            if (_userRealtimeNotifier is not null)
            {
                await _userRealtimeNotifier.DisconnectUserAsync(userId, cancellationToken);
            }

            return Result.Success(new LogoutResponseDto("Todas as sessões foram encerradas com sucesso.", true));
        }

        if (!string.IsNullOrWhiteSpace(request.RefreshToken))
        {
            var tokenHash = _refreshTokenGenerator.ComputeHash(request.RefreshToken);
            var existing = await _refreshTokenRepository.GetByTokenHashAsync(tokenHash, cancellationToken);
            if (existing is not null && existing.UserId == userId && !existing.IsRevoked)
            {
                existing.Revoke(utcNow, "Logout");
                await _refreshTokenRepository.UpdateAsync(existing, cancellationToken);
            }
        }

        if (!string.IsNullOrWhiteSpace(_currentUserService.AccessTokenJti))
        {
            _authStateCache?.RevokeAccessToken(
                _currentUserService.AccessTokenJti,
                _currentUserService.AccessTokenExpiresAtUtc ?? utcNow.AddMinutes(15));
        }

        return Result.Success(new LogoutResponseDto("Sessão encerrada com sucesso.", false));
    }
}
