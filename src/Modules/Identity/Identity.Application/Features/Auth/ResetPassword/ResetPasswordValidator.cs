using FluentValidation;

namespace Identity.Application.Features.Auth.ResetPassword;

public class ResetPasswordValidator : AbstractValidator<ResetPasswordCommand>
{
    public ResetPasswordValidator()
    {
        RuleFor(x => x.Token)
            .NotEmpty().WithMessage("O token de recuperação é obrigatório.")
            .MaximumLength(128).WithMessage("O token de recuperação é inválido.")
            .Matches(AuthInputRules.AsciiPrintableNoSpacesPattern).WithMessage("O token de recuperação é inválido.");

        RuleFor(x => x.NewPassword)
            .NotEmpty().WithMessage("A nova senha é obrigatória.")
            .MinimumLength(AuthInputRules.PasswordMinLength).WithMessage($"A nova senha deve ter no mínimo {AuthInputRules.PasswordMinLength} caracteres.")
            .MaximumLength(AuthInputRules.PasswordMaxLength).WithMessage($"A nova senha deve ter no máximo {AuthInputRules.PasswordMaxLength} caracteres.")
            .Matches(AuthInputRules.AsciiPrintableNoSpacesPattern).WithMessage("A nova senha deve conter apenas caracteres ASCII padrão (letras, números e símbolos de teclado), sem espaços, emojis ou caracteres de outro idioma.");

        RuleFor(x => x.ConfirmPassword)
            .Equal(x => x.NewPassword).WithMessage("A nova senha e a confirmação de senha não conferem.");
    }
}
