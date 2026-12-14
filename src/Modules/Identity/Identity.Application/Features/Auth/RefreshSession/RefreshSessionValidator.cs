using FluentValidation;

namespace Identity.Application.Features.Auth.RefreshSession;

public class RefreshSessionValidator : AbstractValidator<RefreshSessionCommand>
{
    public RefreshSessionValidator()
    {
        RuleFor(x => x.RefreshToken)
            .NotEmpty().WithMessage("Refresh token é obrigatório.")
            .MaximumLength(512).WithMessage("Refresh token inválido.");
    }
}
