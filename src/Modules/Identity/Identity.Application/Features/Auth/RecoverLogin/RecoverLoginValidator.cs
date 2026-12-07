using FluentValidation;

namespace Identity.Application.Features.Auth.RecoverLogin;

public class RecoverLoginValidator : AbstractValidator<RecoverLoginQuery>
{
    public RecoverLoginValidator()
    {
        RuleFor(x => x.Token)
            .NotEmpty().WithMessage("O token de recuperação é obrigatório.")
            .MaximumLength(128).WithMessage("O token de recuperação é inválido.")
            .Matches(AuthInputRules.AsciiPrintableNoSpacesPattern).WithMessage("O token de recuperação é inválido.");
    }
}
