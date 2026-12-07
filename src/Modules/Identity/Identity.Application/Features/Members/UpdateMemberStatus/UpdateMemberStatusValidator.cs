using FluentValidation;
using Identity.Application.Features.Auth;

namespace Identity.Application.Features.Members.UpdateMemberStatus;

public class UpdateMemberStatusValidator : AbstractValidator<UpdateMemberStatusCommand>
{
    public UpdateMemberStatusValidator()
    {
        RuleFor(x => x.UserId)
            .NotEmpty()
            .WithMessage("O ID do membro é obrigatório.");

        RuleFor(x => x.Reason)
            .MaximumLength(AuthInputRules.ReasonMaxLength)
            .WithMessage($"O motivo deve ter no máximo {AuthInputRules.ReasonMaxLength} caracteres.")
            .Matches(AuthInputRules.SafeReasonPattern)
            .WithMessage("O motivo contém caracteres inválidos ou não permitidos.")
            .When(x => !string.IsNullOrWhiteSpace(x.Reason));
    }
}
