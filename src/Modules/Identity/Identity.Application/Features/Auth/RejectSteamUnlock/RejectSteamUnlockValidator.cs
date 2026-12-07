using FluentValidation;

namespace Identity.Application.Features.Auth.RejectSteamUnlock;

public class RejectSteamUnlockValidator : AbstractValidator<RejectSteamUnlockCommand>
{
    public RejectSteamUnlockValidator()
    {
        RuleFor(x => x.RequestId)
            .NotEmpty()
            .WithMessage("O ID da solicitação é obrigatório.");

        RuleFor(x => x.Reason)
            .MaximumLength(AuthInputRules.ReasonMaxLength)
            .WithMessage($"O motivo deve ter no máximo {AuthInputRules.ReasonMaxLength} caracteres.")
            .Matches(AuthInputRules.SafeReasonPattern)
            .WithMessage("O motivo contém caracteres inválidos ou não permitidos.")
            .When(x => !string.IsNullOrWhiteSpace(x.Reason));
    }
}
