using FluentValidation;
using Identity.Application.Features.Auth;

namespace Identity.Application.Features.Members.GetPublicMembers;

public class GetPublicMembersValidator : AbstractValidator<GetPublicMembersQuery>
{
    public GetPublicMembersValidator()
    {
        RuleFor(x => x.Search)
            .MaximumLength(AuthInputRules.SearchMaxLength)
            .WithMessage($"O termo de busca deve ter no máximo {AuthInputRules.SearchMaxLength} caracteres.")
            .Matches(AuthInputRules.SafeReasonPattern)
            .WithMessage("O termo de busca contém caracteres inválidos.")
            .When(x => !string.IsNullOrWhiteSpace(x.Search));

        RuleFor(x => x.Role)
            .MaximumLength(50)
            .WithMessage("O filtro de role deve ter no máximo 50 caracteres.")
            .When(x => !string.IsNullOrWhiteSpace(x.Role));
    }
}
