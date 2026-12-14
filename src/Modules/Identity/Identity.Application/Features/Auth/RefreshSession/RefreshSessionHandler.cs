using BuildingBlocks.Domain;
using Identity.Application.Common.Interfaces;
using Identity.Contracts.Auth;
using Identity.Domain.Entities;
using Identity.Domain.Repositories;
using MediatR;

namespace Identity.Application.Features.Auth.RefreshSession;

public class RefreshSessionHandler : IRequestHandler<RefreshSessionCommand, Result<AuthSessionDto>>
{
    private readonly IRefreshTokenRepository _refreshTokenRepository;
    private readonly IRefreshTokenGenerator _refreshTokenGenerator;
    private readonly IUserRepository _userRepository;
    private readonly IJwtTokenGenerator _jwtTokenGenerator;
    private readonly IRootOwnerService? _rootOwnerService;
    private readonly IUserAuthStateCache? _authStateCache;
    private readonly IUserRealtimeNotifier? _userRealtimeNotifier;

    public RefreshSessionHandler(
        IRefreshTokenRepository refreshTokenRepository,
        IRefreshTokenGenerator refreshTokenGenerator,
        IUserRepository userRepository,
        IJwtTokenGenerator jwtTokenGenerator,
        IRootOwnerService? rootOwnerService = null,
        IUserAuthStateCache? authStateCache = null,
        IUserRealtimeNotifier? userRealtimeNotifier = null)
    {
        _refreshTokenRepository = refreshTokenRepository;
        _refreshTokenGenerator = refreshTokenGenerator;
        _userRepository = userRepository;
        _jwtTokenGenerator = jwtTokenGenerator;
        _rootOwnerService = rootOwnerService;
        _authStateCache = authStateCache;
        _userRealtimeNotifier = userRealtimeNotifier;
    }

    public async Task<Result<AuthSessionDto>> Handle(RefreshSessionCommand request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.RefreshToken))
        {
            return Result.Failure<AuthSessionDto>("Refresh token é obrigatório.");
        }

        var tokenHash = _refreshTokenGenerator.ComputeHash(request.RefreshToken);
        var existing = await _refreshTokenRepository.GetByTokenHashAsync(tokenHash, cancellationToken);
        if (existing is null)
        {
            return Result.Failure<AuthSessionDto>("Sessão inválida ou expirada. Faça login novamente.");
        }

        var utcNow = DateTime.UtcNow;

        // Detecção de reuso: se um token já revogado/rotacionado for reapresentado,
        // revoga toda a família e todas as sessões ativas do usuário imediatamente.
        if (existing.IsRevoked)
        {
            await _refreshTokenRepository.RevokeFamilyAsync(existing.FamilyId, utcNow, "ReuseDetected", cancellationToken);
            await _refreshTokenRepository.RevokeAllForUserAsync(existing.UserId, utcNow, "ReuseDetected", cancellationToken);

            var compromisedUser = await _userRepository.GetByIdAsync(existing.UserId, cancellationToken);
            if (compromisedUser is not null)
            {
                compromisedUser.RevokeAllSessions(utcNow);
                await _userRepository.UpdateAsync(compromisedUser, cancellationToken);
            }

            _authStateCache?.Invalidate(existing.UserId);
            if (_userRealtimeNotifier is not null)
            {
                await _userRealtimeNotifier.DisconnectUserAsync(existing.UserId, cancellationToken);
            }

            return Result.Failure<AuthSessionDto>(
                "Atividade suspeita detectada na sessão. Por segurança, todas as sessões foram encerradas. Faça login novamente.");
        }

        if (existing.IsExpired(utcNow))
        {
            return Result.Failure<AuthSessionDto>("Sessão expirada. Faça login novamente.");
        }

        var user = await _userRepository.GetByIdAsync(existing.UserId, cancellationToken);
        if (user is null)
        {
            existing.Revoke(utcNow, "UserNotFound");
            await _refreshTokenRepository.UpdateAsync(existing, cancellationToken);
            return Result.Failure<AuthSessionDto>("Sessão inválida ou expirada. Faça login novamente.");
        }

        if (!user.IsActive)
        {
            existing.Revoke(utcNow, "AccountDeactivated");
            await _refreshTokenRepository.UpdateAsync(existing, cancellationToken);
            string reasonMsg = string.IsNullOrWhiteSpace(user.StatusReason)
                ? "Sua conta foi desativada pela administração da plataforma."
                : $"Sua conta foi desativada pela administração. Motivo: {user.StatusReason}";
            return Result.Failure<AuthSessionDto>(reasonMsg);
        }

        var newRawToken = _refreshTokenGenerator.GenerateRawToken();
        var newHash = _refreshTokenGenerator.ComputeHash(newRawToken);
        var newExpiresAtUtc = utcNow.AddDays(Math.Max(1, _refreshTokenGenerator.RefreshTokenExpiryDays));

        existing.Rotate(newHash, utcNow);
        var replacement = RefreshToken.Create(
            user.Id,
            newHash,
            newExpiresAtUtc,
            familyId: existing.FamilyId,
            createdAtUtc: utcNow);

        await _refreshTokenRepository.UpdateAsync(existing, cancellationToken);
        await _refreshTokenRepository.AddAsync(replacement, cancellationToken);

        var (accessToken, accessExpiresAtUtc) = _jwtTokenGenerator.GenerateToken(user);

        return Result.Success(user.ToAuthSessionDto(
            accessToken,
            accessExpiresAtUtc,
            isRootOwner: _rootOwnerService?.HasRootOwnerAuthority(user) == true,
            refreshToken: newRawToken,
            refreshTokenExpiresAtUtc: newExpiresAtUtc));
    }
}
