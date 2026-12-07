using BuildingBlocks.Domain;
using Identity.Application.Common.Interfaces;
using Identity.Contracts.Auth;
using Identity.Domain.Entities;
using Identity.Domain.Enums;
using Identity.Domain.Repositories;
using MediatR;

namespace Identity.Application.Features.Auth.ForgotLogin;

public class ForgotLoginHandler : IRequestHandler<ForgotLoginCommand, Result<RecoveryActionResponseDto>>
{
    private const string GenericSuccessMessage =
        "Se o e-mail informado estiver cadastrado em nossa plataforma, o link para visualização do seu login foi gerado com sucesso.";

    private readonly IUserRepository _userRepository;
    private readonly IAccountRecoveryRepository _recoveryRepository;
    private readonly IRootOwnerService? _rootOwnerService;

    public ForgotLoginHandler(
        IUserRepository userRepository,
        IAccountRecoveryRepository recoveryRepository,
        IRootOwnerService? rootOwnerService = null)
    {
        _userRepository = userRepository;
        _recoveryRepository = recoveryRepository;
        _rootOwnerService = rootOwnerService;
    }

    public async Task<Result<RecoveryActionResponseDto>> Handle(
        ForgotLoginCommand request,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Email))
        {
            return Result.Failure<RecoveryActionResponseDto>("O e-mail é obrigatório.");
        }

        var normalizedEmail = request.Email.Trim().ToLowerInvariant();
        var user = await _userRepository.GetByEmailAsync(normalizedEmail, cancellationToken);

        // Prevenção de Enumeração de Contas (OWASP) + Blindagem do Root Owner
        if (user is null || _rootOwnerService?.IsRootOwner(user) == true)
        {
            return Result.Success(new RecoveryActionResponseDto(GenericSuccessMessage));
        }

        // Invalida tokens anteriores ativos do mesmo tipo para evitar acúmulo ilimitado no banco
        await _recoveryRepository.InvalidateActiveTokensAsync(user.Id, RecoveryTokenType.LoginRecovery, cancellationToken);

        // Token expira em 24 horas para recuperação de login
        var recoveryToken = new AccountRecoveryToken(
            user.Id,
            user.Email,
            RecoveryTokenType.LoginRecovery,
            TimeSpan.FromHours(24)
        );

        await _recoveryRepository.AddAsync(recoveryToken, cancellationToken);

        return Result.Success(new RecoveryActionResponseDto(GenericSuccessMessage));
    }
}
