using FluentValidation;
using Tournaments.Application.Common.Validation;

namespace Tournaments.Application.Features.Security.UpdateSystemSecuritySettings;

public class UpdateSystemSecuritySettingsValidator : AbstractValidator<UpdateSystemSecuritySettingsCommand>
{
    public UpdateSystemSecuritySettingsValidator()
    {
        RuleFor(x => x.Message)
            .MaximumLength(1000)
            .WithMessage("A mensagem de motivo não pode ultrapassar 1000 caracteres.")
            .Matches(TournamentInputRules.SafeReasonPattern)
            .WithMessage("A mensagem de motivo contém caracteres inválidos ou não permitidos.")
            .When(x => !string.IsNullOrWhiteSpace(x.Message));
    }
}
