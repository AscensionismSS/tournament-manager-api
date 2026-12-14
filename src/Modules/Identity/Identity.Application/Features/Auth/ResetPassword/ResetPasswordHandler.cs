using BuildingBlocks.Domain;
using Identity.Application.Common.Interfaces;
using Identity.Contracts.Auth;
using Identity.Domain.Enums;
using Identity.Domain.Repositories;
using MediatR;

namespace Identity.Application.Features.Auth.ResetPassword;

public class ResetPasswordHandler : IRequestHandler<ResetPasswordCommand, Result<RecoveryActionResponseDto>>
{
    private readonly IUserRepository _userRepository;
    private readonly IAccountRecoveryRepository _recoveryRepository;
    private readonly IPasswordHasher _passwordHasher;
    private readonly IRootOwnerService? _rootOwnerService;
    private readonly IUserAuthStateCache? _authStateCache;
    private readonly IUserRealtimeNotifier? _userRealtimeNotifier;
    private readonly IRefreshTokenRepository? _refreshTokenRepository;

    public ResetPasswordHandler(
        IUserRepository userRepository,
        IAccountRecoveryRepository recoveryRepository,
        IPasswordHasher passwordHasher,
        IRootOwnerService? rootOwnerService = null,
        IUserAuthStateCache? authStateCache = null,
        IUserRealtimeNotifier? userRealtimeNotifier = null,
        IRefreshTokenRepository? refreshTokenRepository = null)
    {
        _userRepository = userRepository;
        _recoveryRepository = recoveryRepository;
        _passwordHasher = passwordHasher;
        _rootOwnerService = rootOwnerService;
        _authStateCache = authStateCache;
        _userRealtimeNotifier = userRealtimeNotifier;
        _refreshTokenRepository = refreshTokenRepository;
    }

    public async Task<Result<RecoveryActionResponseDto>> Handle(
        ResetPasswordCommand request,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Token))
        {
            return Result.Failure<RecoveryActionResponseDto>("O token de recuperação é obrigatório.");
        }

        if (string.IsNullOrWhiteSpace(request.NewPassword) || request.NewPassword.Length < AuthInputRules.PasswordMinLength)
        {
            return Result.Failure<RecoveryActionResponseDto>($"A nova senha deve ter no mínimo {AuthInputRules.PasswordMinLength} caracteres.");
        }

        if (request.NewPassword != request.ConfirmPassword)
        {
            return Result.Failure<RecoveryActionResponseDto>("A nova senha e a confirmação de senha não conferem.");
        }

        var recoveryToken = await _recoveryRepository.GetByTokenAsync(request.Token.Trim().ToLowerInvariant(), cancellationToken);
        if (recoveryToken is null || recoveryToken.Type != RecoveryTokenType.PasswordReset || !recoveryToken.IsActive(DateTime.UtcNow))
        {
            return Result.Failure<RecoveryActionResponseDto>("Link de redefinição de senha inválido ou expirado.");
        }

        var user = await _userRepository.GetByIdAsync(recoveryToken.UserId, cancellationToken);
        if (user is null || _rootOwnerService?.IsRootOwner(user) == true)
        {
            return Result.Failure<RecoveryActionResponseDto>(
                user is null
                    ? "Usuário associado ao token não foi encontrado."
                    : "Link de redefinição de senha inválido ou expirado.");
        }

        // Atualiza a senha com hash seguro PBKDF2 e revoga sessões JWT anteriores
        var newHash = _passwordHasher.HashPassword(request.NewPassword);
        user.UpdatePassword(newHash, revokeExistingSessions: true);
        await _userRepository.UpdateAsync(user, cancellationToken);

        // Invalida o token para uso único e quaisquer outros tokens de reset pendentes
        recoveryToken.Consume(DateTime.UtcNow);
        await _recoveryRepository.UpdateAsync(recoveryToken, cancellationToken);
        await _recoveryRepository.InvalidateActiveTokensAsync(user.Id, RecoveryTokenType.PasswordReset, cancellationToken);

        if (_refreshTokenRepository is not null)
        {
            await _refreshTokenRepository.RevokeAllForUserAsync(user.Id, DateTime.UtcNow, "PasswordReset", cancellationToken);
        }

        _authStateCache?.Invalidate(user.Id);
        if (_userRealtimeNotifier is not null)
        {
            await _userRealtimeNotifier.DisconnectUserAsync(user.Id, cancellationToken);
        }

        return Result.Success(new RecoveryActionResponseDto("Senha redefinida com sucesso. Você já pode fazer login com sua nova senha."));
    }
}
