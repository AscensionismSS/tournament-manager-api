using FluentValidation;

namespace Identity.Application.Features.Auth.ForgotLogin;

public class ForgotLoginValidator : AbstractValidator<ForgotLoginCommand>
{
    public ForgotLoginValidator()
    {
        RuleFor(x => x.Email)
            .NotEmpty().WithMessage("O e-mail é obrigatório.")
            .MaximumLength(256).WithMessage("O e-mail deve ter no máximo 256 caracteres.")
            .EmailAddress().WithMessage("O e-mail fornecido possui formato inválido.");
    }
}
