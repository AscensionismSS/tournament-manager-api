using BuildingBlocks.Domain;
using Identity.Application.Common.Interfaces;
using Identity.Contracts.Auth;
using Identity.Domain.Enums;
using Identity.Domain.Repositories;
using MediatR;

namespace Identity.Application.Features.Auth.RecoverLogin;

public class RecoverLoginHandler : IRequestHandler<RecoverLoginQuery, Result<RecoveredLoginDto>>
{
    private readonly IUserRepository _userRepository;
    private readonly IAccountRecoveryRepository _recoveryRepository;
    private readonly IRootOwnerService? _rootOwnerService;

    public RecoverLoginHandler(
        IUserRepository userRepository,
        IAccountRecoveryRepository recoveryRepository,
        IRootOwnerService? rootOwnerService = null)
    {
        _userRepository = userRepository;
        _recoveryRepository = recoveryRepository;
        _rootOwnerService = rootOwnerService;
    }

    public async Task<Result<RecoveredLoginDto>> Handle(
        RecoverLoginQuery request,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Token))
        {
            return Result.Failure<RecoveredLoginDto>("O token de recuperação é obrigatório.");
        }

        var recoveryToken = await _recoveryRepository.GetByTokenAsync(request.Token.Trim().ToLowerInvariant(), cancellationToken);
        if (recoveryToken is null || recoveryToken.Type != RecoveryTokenType.LoginRecovery || !recoveryToken.IsActive(DateTime.UtcNow))
        {
            return Result.Failure<RecoveredLoginDto>("Link de recuperação de login inválido ou expirado.");
        }

        var user = await _userRepository.GetByIdAsync(recoveryToken.UserId, cancellationToken);
        if (user is null || _rootOwnerService?.IsRootOwner(user) == true)
        {
            return Result.Failure<RecoveredLoginDto>(
                user is null
                    ? "Usuário associado ao link de recuperação não foi encontrado."
                    : "Link de recuperação de login inválido ou expirado.");
        }

        // Uso único para proteção de privacidade
        recoveryToken.Consume(DateTime.UtcNow);
        await _recoveryRepository.UpdateAsync(recoveryToken, cancellationToken);

        return Result.Success(new RecoveredLoginDto(user.DisplayName, user.Email));
    }
}
