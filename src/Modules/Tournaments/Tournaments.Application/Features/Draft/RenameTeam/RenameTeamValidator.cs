using FluentValidation;
using Tournaments.Application.Common.Validation;

namespace Tournaments.Application.Features.Draft.RenameTeam;

public class RenameTeamValidator : AbstractValidator<RenameTeamCommand>
{
    public RenameTeamValidator()
    {
        RuleFor(x => x.DraftSessionId).NotEmpty().WithMessage("O ID da sessão de draft é obrigatório.");
        RuleFor(x => x.TeamId).NotEmpty().WithMessage("O ID da equipe é obrigatório.");
        RuleFor(x => x.NewName)
            .Must(name => name!.Trim().Length >= TournamentInputRules.TeamNameMinLength && name.Trim().Length <= TournamentInputRules.TeamNameMaxLength)
            .WithMessage($"O nome da equipe deve ter entre {TournamentInputRules.TeamNameMinLength} e {TournamentInputRules.TeamNameMaxLength} caracteres quando informado.")
            .Must(name => System.Text.RegularExpressions.Regex.IsMatch(name!.Trim(), TournamentInputRules.TeamAndTournamentNamePattern))
            .WithMessage("O nome da equipe contém caracteres inválidos ou não permitidos.")
            .When(x => !string.IsNullOrWhiteSpace(x.NewName));
        RuleFor(x => x.ExpectedVersion).GreaterThanOrEqualTo(0).WithMessage("A versão esperada deve ser maior ou igual a zero.");
    }
}
