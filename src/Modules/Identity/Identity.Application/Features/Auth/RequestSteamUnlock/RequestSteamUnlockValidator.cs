using FluentValidation;

namespace Identity.Application.Features.Auth.RequestSteamUnlock;

public class RequestSteamUnlockValidator : AbstractValidator<RequestSteamUnlockCommand>
{
    public RequestSteamUnlockValidator()
    {
        RuleFor(x => x.Reason)
            .MaximumLength(AuthInputRules.ReasonMaxLength)
            .WithMessage($"O motivo deve ter no máximo {AuthInputRules.ReasonMaxLength} caracteres.")
            .Matches(AuthInputRules.SafeReasonPattern)
            .WithMessage("O motivo contém caracteres inválidos ou não permitidos.")
            .When(x => !string.IsNullOrWhiteSpace(x.Reason));
    }
}
