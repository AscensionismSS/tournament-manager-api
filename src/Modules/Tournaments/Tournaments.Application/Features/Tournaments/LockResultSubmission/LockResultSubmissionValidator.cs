using FluentValidation;
using Tournaments.Application.Common.Validation;

namespace Tournaments.Application.Features.Tournaments.LockResultSubmission;

public class LockResultSubmissionValidator : AbstractValidator<LockResultSubmissionCommand>
{
    public LockResultSubmissionValidator()
    {
        RuleFor(x => x.TournamentId)
            .NotEmpty()
            .WithMessage("O ID do torneio é obrigatório.");

        RuleFor(x => x.Reason)
            .MaximumLength(TournamentInputRules.ReasonMaxLength)
            .WithMessage($"O motivo do bloqueio deve ter no máximo {TournamentInputRules.ReasonMaxLength} caracteres.")
            .Matches(TournamentInputRules.SafeReasonPattern)
            .WithMessage("O motivo do bloqueio contém caracteres inválidos ou não permitidos.")
            .When(x => !string.IsNullOrWhiteSpace(x.Reason));
    }
}
