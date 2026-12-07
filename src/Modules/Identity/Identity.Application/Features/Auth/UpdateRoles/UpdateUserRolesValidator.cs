using FluentValidation;
using Identity.Domain.Enums;

namespace Identity.Application.Features.Auth.UpdateRoles;

public class UpdateUserRolesValidator : AbstractValidator<UpdateUserRolesCommand>
{
    public UpdateUserRolesValidator()
    {
        RuleFor(x => x.Roles)
            .NotNull().WithMessage("Selecione ao menos uma função no Dota 2.")
            .NotEmpty().WithMessage("Selecione ao menos uma função no Dota 2.")
            .Must(roles => roles.Count <= 10).WithMessage("Quantidade máxima de funções excedida.")
            .Must(roles => roles.All(r => Enum.IsDefined(typeof(DotaRole), r)))
            .WithMessage("Uma ou mais funções informadas são inválidas.");

        RuleFor(x => x.PreferredRole)
            .Must(r => !r.HasValue || Enum.IsDefined(typeof(DotaRole), r.Value))
            .WithMessage("A função favorita informada é inválida.");
    }
}
