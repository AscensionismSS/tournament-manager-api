using FluentValidation;
using Tournaments.Application.Common.Validation;

namespace Tournaments.Application.Features.Tournaments.AddTeamToTournament;

public class AddTeamToTournamentValidator : AbstractValidator<AddTeamToTournamentCommand>
{
    public AddTeamToTournamentValidator()
    {
        RuleFor(x => x.TournamentId).NotEmpty().WithMessage("O ID do torneio é obrigatório.");
        RuleFor(x => x.TeamId).NotEmpty().WithMessage("O ID da equipe é obrigatório.");
        RuleFor(x => x.TeamName)
            .NotEmpty().WithMessage("O nome da equipe é obrigatório.")
            .MinimumLength(TournamentInputRules.TeamNameMinLength).WithMessage($"O nome da equipe deve ter no mínimo {TournamentInputRules.TeamNameMinLength} caracteres.")
            .MaximumLength(TournamentInputRules.TeamNameMaxLength).WithMessage($"O nome da equipe pode ter no máximo {TournamentInputRules.TeamNameMaxLength} caracteres.")
            .Matches(TournamentInputRules.TeamAndTournamentNamePattern).WithMessage("O nome da equipe contém caracteres inválidos ou não permitidos.");
    }
}
