using BuildingBlocks.Domain;
using Identity.Application.Common.Interfaces;
using Identity.Contracts.Auth;
using Identity.Domain.Entities;
using Identity.Domain.Repositories;
using MediatR;

namespace Identity.Application.Features.Auth.Login;

public class LoginHandler : IRequestHandler<LoginCommand, Result<AuthSessionDto>>
{
    // Hash PBKDF2 dummy (600k iterações) para mitigar timing side-channel quando o usuário não existe
    private const string DummyPasswordHash =
        "0000000000000000000000000000000000000000000000000000000000000000:00000000000000000000000000000000:600000:SHA256";

    private readonly IUserRepository _userRepository;
    private readonly IPasswordHasher _passwordHasher;
    private readonly IJwtTokenGenerator _jwtTokenGenerator;
    private readonly IRootOwnerService? _rootOwnerService;
    private readonly IRefreshTokenRepository? _refreshTokenRepository;
    private readonly IRefreshTokenGenerator? _refreshTokenGenerator;

    public LoginHandler(
        IUserRepository userRepository,
        IPasswordHasher passwordHasher,
        IJwtTokenGenerator jwtTokenGenerator,
        IRootOwnerService? rootOwnerService = null,
        IRefreshTokenRepository? refreshTokenRepository = null,
        IRefreshTokenGenerator? refreshTokenGenerator = null)
    {
        _userRepository = userRepository;
        _passwordHasher = passwordHasher;
        _jwtTokenGenerator = jwtTokenGenerator;
        _rootOwnerService = rootOwnerService;
        _refreshTokenRepository = refreshTokenRepository;
        _refreshTokenGenerator = refreshTokenGenerator;
    }

    public async Task<Result<AuthSessionDto>> Handle(LoginCommand request, CancellationToken cancellationToken)
    {
        var user = await _userRepository.GetByIdentifierAsync(request.Identifier.Trim(), cancellationToken);
        if (user is null)
        {
            _passwordHasher.VerifyPassword(request.Password, DummyPasswordHash);
            return Result.Failure<AuthSessionDto>("Credenciais inválidas.");
        }

        bool isPasswordValid = _passwordHasher.VerifyPassword(request.Password, user.PasswordHash);
        if (!isPasswordValid)
        {
            return Result.Failure<AuthSessionDto>("Credenciais inválidas.");
        }

        if (!user.IsActive)
        {
            string reasonMsg = string.IsNullOrWhiteSpace(user.StatusReason)
                ? "Sua conta foi desativada pela administração da plataforma."
                : $"Sua conta foi desativada pela administração. Motivo: {user.StatusReason}";
            return Result.Failure<AuthSessionDto>(reasonMsg);
        }

        if (_passwordHasher.NeedsRehash(user.PasswordHash))
        {
            user.UpdatePassword(_passwordHasher.HashPassword(request.Password), revokeExistingSessions: false);
        }

        user.RecordLogin();
        await _userRepository.UpdateAsync(user, cancellationToken);

        var (token, expiresAtUtc) = _jwtTokenGenerator.GenerateToken(user);

        string? rawRefreshToken = null;
        DateTime? refreshTokenExpiresAtUtc = null;
        if (_refreshTokenRepository is not null && _refreshTokenGenerator is not null)
        {
            rawRefreshToken = _refreshTokenGenerator.GenerateRawToken();
            var refreshHash = _refreshTokenGenerator.ComputeHash(rawRefreshToken);
            var utcNow = DateTime.UtcNow;
            var refreshExpiresAtUtc = utcNow.AddDays(Math.Max(1, _refreshTokenGenerator.RefreshTokenExpiryDays));
            var refreshEntity = RefreshToken.Create(user.Id, refreshHash, refreshExpiresAtUtc, createdAtUtc: utcNow);
            await _refreshTokenRepository.AddAsync(refreshEntity, cancellationToken);
            refreshTokenExpiresAtUtc = refreshEntity.ExpiresAtUtc;
        }

        return Result.Success(user.ToAuthSessionDto(
            token,
            expiresAtUtc,
            isRootOwner: _rootOwnerService?.HasRootOwnerAuthority(user) == true,
            refreshToken: rawRefreshToken,
            refreshTokenExpiresAtUtc: refreshTokenExpiresAtUtc));
    }
}
