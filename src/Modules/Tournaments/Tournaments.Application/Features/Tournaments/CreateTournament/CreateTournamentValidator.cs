using FluentValidation;
using Tournaments.Application.Common.Validation;

namespace Tournaments.Application.Features.Tournaments.CreateTournament;

public class CreateTournamentValidator : AbstractValidator<CreateTournamentCommand>
{
    public CreateTournamentValidator()
    {
        RuleFor(x => x.Name)
            .NotEmpty().WithMessage("O nome do torneio é obrigatório.")
            .MinimumLength(TournamentInputRules.TournamentNameMinLength).WithMessage($"O nome do torneio deve ter no mínimo {TournamentInputRules.TournamentNameMinLength} caracteres.")
            .MaximumLength(TournamentInputRules.TournamentNameMaxLength).WithMessage($"O nome do torneio pode ter no máximo {TournamentInputRules.TournamentNameMaxLength} caracteres.")
            .Matches(TournamentInputRules.TeamAndTournamentNamePattern).WithMessage("O nome do torneio contém caracteres inválidos ou não permitidos.");

        RuleFor(x => x.BannerUrl)
            .MaximumLength(TournamentInputRules.UrlMaxLength).WithMessage($"A URL do banner deve ter no máximo {TournamentInputRules.UrlMaxLength} caracteres.")
            .Must(TournamentInputRules.IsValidBannerUrl)
            .WithMessage("O caminho do banner deve começar com '/uploads/banners/' e não pode conter sequências inválidas.")
            .When(x => !string.IsNullOrWhiteSpace(x.BannerUrl));

        RuleFor(x => x.TeamCount)
            .InclusiveBetween(4, 8).WithMessage("A quantidade de equipes deve ser entre 4 e 8.");

        RuleFor(x => x.GroupCount)
            .InclusiveBetween(1, 2).WithMessage("A quantidade de grupos permitida é 1 ou 2.");
    }
}
