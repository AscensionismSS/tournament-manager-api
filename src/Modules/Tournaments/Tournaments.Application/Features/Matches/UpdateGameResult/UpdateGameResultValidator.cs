using FluentValidation;
using Tournaments.Domain.Entities;

namespace Tournaments.Application.Features.Matches.UpdateGameResult;

public class UpdateGameResultValidator : AbstractValidator<UpdateGameResultCommand>
{
    public UpdateGameResultValidator()
    {
        RuleFor(x => x.MatchSeriesId)
            .NotEmpty().WithMessage("O ID da série é obrigatório.");

        RuleFor(x => x.GameNumber)
            .GreaterThan(0).WithMessage("O número do jogo deve ser maior que zero.");

        RuleFor(x => x.WinnerTeamId)
            .NotEmpty().WithMessage("O time vencedor é obrigatório.");

        RuleFor(x => x.DurationSeconds)
            .GreaterThan(0).WithMessage("A duração da partida deve ser maior que zero.")
            .LessThanOrEqualTo(MatchGame.MaxManualDurationSeconds).WithMessage("A duração da partida não pode exceder 9:59:59 (35999 segundos).");

        RuleFor(x => x.TeamAKills)
            .InclusiveBetween(MatchGame.MinManualKills, MatchGame.MaxManualKills).WithMessage("O número de abates da equipe A deve estar entre 0 e 999.");

        RuleFor(x => x.TeamBKills)
            .InclusiveBetween(MatchGame.MinManualKills, MatchGame.MaxManualKills).WithMessage("O número de abates da equipe B deve estar entre 0 e 999.");
    }
}
