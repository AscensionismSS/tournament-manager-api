using FluentValidation;

namespace Identity.Application.Features.Auth.GetRecoveryRequests;

public class GetRecoveryRequestsValidator : AbstractValidator<GetRecoveryRequestsQuery>
{
    public GetRecoveryRequestsValidator()
    {
        RuleFor(x => x.Search)
            .MaximumLength(AuthInputRules.SearchMaxLength)
            .WithMessage($"O termo de busca deve ter no máximo {AuthInputRules.SearchMaxLength} caracteres.")
            .Matches(AuthInputRules.SafeReasonPattern)
            .WithMessage("O termo de busca contém caracteres inválidos.")
            .When(x => !string.IsNullOrWhiteSpace(x.Search));
    }
}
