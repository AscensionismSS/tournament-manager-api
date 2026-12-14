using BuildingBlocks.Domain;
using Identity.Application.Common.Interfaces;
using Identity.Contracts.Auth;
using Identity.Domain.Entities;
using Identity.Domain.Repositories;
using MediatR;

namespace Identity.Application.Features.Auth.RegisterWithInvitation;

public class RegisterWithInvitationHandler : IRequestHandler<RegisterWithInvitationCommand, Result<AuthSessionDto>>
{
    private readonly IInvitationRepository _invitationRepository;
    private readonly IUserRepository _userRepository;
    private readonly IPasswordHasher _passwordHasher;
    private readonly IJwtTokenGenerator _jwtTokenGenerator;
    private readonly IOpenDotaProfileService _openDotaProfileService;
    private readonly IRootOwnerService? _rootOwnerService;
    private readonly IRefreshTokenRepository? _refreshTokenRepository;
    private readonly IRefreshTokenGenerator? _refreshTokenGenerator;

    public RegisterWithInvitationHandler(
        IInvitationRepository invitationRepository,
        IUserRepository userRepository,
        IPasswordHasher passwordHasher,
        IJwtTokenGenerator jwtTokenGenerator,
        IOpenDotaProfileService openDotaProfileService,
        IRootOwnerService? rootOwnerService = null,
        IRefreshTokenRepository? refreshTokenRepository = null,
        IRefreshTokenGenerator? refreshTokenGenerator = null)
    {
        _invitationRepository = invitationRepository;
        _userRepository = userRepository;
        _passwordHasher = passwordHasher;
        _jwtTokenGenerator = jwtTokenGenerator;
        _openDotaProfileService = openDotaProfileService;
        _rootOwnerService = rootOwnerService;
        _refreshTokenRepository = refreshTokenRepository;
        _refreshTokenGenerator = refreshTokenGenerator;
    }

    public async Task<Result<AuthSessionDto>> Handle(RegisterWithInvitationCommand request, CancellationToken cancellationToken)
    {
        var invitation = await _invitationRepository.GetByCodeAsync(request.Code.Trim(), cancellationToken);
        if (invitation is null)
        {
            return Result.Failure<AuthSessionDto>("Convite não encontrado ou inválido.");
        }

        if (invitation.IsUsed)
        {
            return Result.Failure<AuthSessionDto>("Este convite já foi utilizado.");
        }

        if (invitation.IsRevoked)
        {
            return Result.Failure<AuthSessionDto>("Este convite foi desativado pelo administrador.");
        }

        if (invitation.IsExpired)
        {
            return Result.Failure<AuthSessionDto>("Este convite expirou.");
        }

        if (string.IsNullOrWhiteSpace(request.Email) || !string.Equals(request.Email.Trim(), invitation.Email, StringComparison.OrdinalIgnoreCase))
        {
            return Result.Failure<AuthSessionDto>("O email informado não corresponde ao email deste convite.");
        }

        var trimmedDisplayName = request.DisplayName?.Trim() ?? string.Empty;
        if (trimmedDisplayName.Length < 2)
        {
            return Result.Failure<AuthSessionDto>("O nome de usuário/login deve ter no mínimo 2 caracteres.");
        }

        if (!System.Text.RegularExpressions.Regex.IsMatch(trimmedDisplayName, User.DisplayNamePattern))
        {
            return Result.Failure<AuthSessionDto>("O nick da plataforma pode conter apenas letras, números, '.', '-' e '_', sem espaços ou caracteres especiais.");
        }

        if (string.IsNullOrWhiteSpace(request.Password) || request.Password.Length < AuthInputRules.PasswordMinLength)
        {
            return Result.Failure<AuthSessionDto>($"A senha deve ter no mínimo {AuthInputRules.PasswordMinLength} caracteres.");
        }

        bool emailExists = await _userRepository.ExistsByEmailAsync(invitation.Email, cancellationToken);
        if (emailExists)
        {
            return Result.Failure<AuthSessionDto>("Já existe um usuário cadastrado com este e-mail.");
        }

        bool displayNameExists = await _userRepository.ExistsByDisplayNameAsync(trimmedDisplayName, cancellationToken);
        if (displayNameExists)
        {
            return Result.Failure<AuthSessionDto>($"O nome de usuário '{trimmedDisplayName}' já está em uso por outro jogador.");
        }

        // SteamId é obrigatório no cadastro
        if (!request.SteamId.HasValue || !User.IsValidSteamId64(request.SteamId.Value))
        {
            return Result.Failure<AuthSessionDto>("A vinculação da conta Steam é obrigatória para concluir o cadastro. Busque e selecione seu perfil Steam.");
        }

        var existingSteamUser = await _userRepository.GetBySteamIdAsync(request.SteamId.Value, cancellationToken);
        if (existingSteamUser is not null)
        {
            return Result.Failure<AuthSessionDto>("Esta conta Steam já está vinculada a outro jogador na plataforma.");
        }

        string passwordHash = _passwordHasher.HashPassword(request.Password);

        var user = new User(
            invitation.Email,
            passwordHash,
            trimmedDisplayName,
            invitation.TargetRole
        );

        // Vinculação atômica de Steam se fornecida no cadastro
        if (request.SteamId.HasValue && request.SteamId.Value > 0)
        {
            var profile = await _openDotaProfileService.FetchProfileAsync(request.SteamId.Value, cancellationToken);
            string personaName = profile?.PersonaName ?? $"Player_{request.SteamId.Value}";
            string? avatarUrl = profile?.AvatarUrl;
            int? rankTier = profile?.RankTier;
            int? leaderboardRank = profile?.LeaderboardRank;

            user.LinkSteamAccount(request.SteamId.Value, personaName, avatarUrl, rankTier, leaderboardRank);
        }

        invitation.Accept(user.Id);

        await _userRepository.AddAsync(user, cancellationToken);
        await _invitationRepository.UpdateAsync(invitation, cancellationToken);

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
