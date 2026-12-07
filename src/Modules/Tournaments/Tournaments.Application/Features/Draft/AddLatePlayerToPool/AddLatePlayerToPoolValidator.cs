using FluentValidation;
using Tournaments.Application.Common.Validation;

namespace Tournaments.Application.Features.Draft.AddLatePlayerToPool;

public class AddLatePlayerToPoolValidator : AbstractValidator<AddLatePlayerToPoolCommand>
{
    public AddLatePlayerToPoolValidator()
    {
        RuleFor(x => x.DraftSessionId).NotEmpty().WithMessage("O ID da sessão de draft é obrigatório.");
        RuleFor(x => x.PlayerId).NotEmpty().WithMessage("O ID do jogador é obrigatório.");
        RuleFor(x => x.Name)
            .NotEmpty().WithMessage("O nome do jogador é obrigatório.")
            .MinimumLength(TournamentInputRules.DraftPlayerNameMinLength).WithMessage($"O nome do jogador deve ter no mínimo {TournamentInputRules.DraftPlayerNameMinLength} caracteres.")
            .MaximumLength(TournamentInputRules.DraftPlayerNameMaxLength).WithMessage($"O nome do jogador pode ter no máximo {TournamentInputRules.DraftPlayerNameMaxLength} caracteres.")
            .Matches(TournamentInputRules.DraftPlayerNamePattern).WithMessage("O nome do jogador contém caracteres inválidos ou não permitidos.");

        RuleFor(x => x.ExternalUserId)
            .MaximumLength(TournamentInputRules.ExternalUserIdMaxLength)
            .WithMessage($"O identificador externo deve ter no máximo {TournamentInputRules.ExternalUserIdMaxLength} caracteres.")
            .When(x => !string.IsNullOrWhiteSpace(x.ExternalUserId));

        RuleFor(x => x.PreferredRole)
            .MaximumLength(TournamentInputRules.PreferredRoleMaxLength)
            .WithMessage($"A função favorita deve ter no máximo {TournamentInputRules.PreferredRoleMaxLength} caracteres.")
            .When(x => !string.IsNullOrWhiteSpace(x.PreferredRole));

        RuleFor(x => x.AvatarUrl)
            .MaximumLength(TournamentInputRules.UrlMaxLength)
            .WithMessage($"A URL do avatar deve ter no máximo {TournamentInputRules.UrlMaxLength} caracteres.")
            .Must(url => TournamentInputRules.IsValidHttpOrBannerUrl(url))
            .WithMessage("A URL do avatar deve ser um endereço http/https válido.")
            .When(x => !string.IsNullOrWhiteSpace(x.AvatarUrl));
    }
}
