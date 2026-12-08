using FluentValidation;
using Identity.Domain.Entities;

namespace Identity.Application.Features.Auth.RegisterWithInvitation;

public class RegisterWithInvitationValidator : AbstractValidator<RegisterWithInvitationCommand>
{
    public RegisterWithInvitationValidator()
    {
        RuleFor(x => x.Code)
            .NotEmpty().WithMessage("O código de convite é obrigatório.")
            .MaximumLength(64).WithMessage("O código de convite deve ter no máximo 64 caracteres.")
            .Matches(AuthInputRules.AsciiPrintableNoSpacesPattern).WithMessage("O código de convite contém caracteres inválidos.");

        RuleFor(x => x.DisplayName)
            .NotEmpty().WithMessage("O nome de exibição é obrigatório.")
            .MinimumLength(User.DisplayNameMinLength).WithMessage($"O nome deve ter no mínimo {User.DisplayNameMinLength} caracteres.")
            .MaximumLength(User.DisplayNameMaxLength).WithMessage($"O nome deve ter no máximo {User.DisplayNameMaxLength} caracteres.")
            .Matches(User.DisplayNamePattern).WithMessage("O nick da plataforma pode conter apenas letras, números, '.', '-' e '_', sem espaços ou caracteres especiais.");

        RuleFor(x => x.Password)
            .NotEmpty().WithMessage("A senha é obrigatória.")
            .MinimumLength(AuthInputRules.PasswordMinLength).WithMessage($"A senha deve ter no mínimo {AuthInputRules.PasswordMinLength} caracteres.")
            .MaximumLength(AuthInputRules.PasswordMaxLength).WithMessage($"A senha deve ter no máximo {AuthInputRules.PasswordMaxLength} caracteres.")
            .Matches(AuthInputRules.AsciiPrintableNoSpacesPattern).WithMessage("A senha deve conter apenas caracteres ASCII padrão (letras, números e símbolos de teclado), sem espaços, emojis ou caracteres de outro idioma.");

        RuleFor(x => x.Email)
            .NotEmpty().WithMessage("O email é obrigatório.")
            .MaximumLength(256).WithMessage("O email deve ter no máximo 256 caracteres.")
            .EmailAddress().WithMessage("O email fornecido possui formato inválido.");

        RuleFor(x => x.SteamId)
            .NotNull().WithMessage("A vinculação da conta Steam é obrigatória para o cadastro.")
            .Must(id => id.HasValue && User.IsValidSteamId64(id.Value)).WithMessage("SteamID inválido. Faça a busca e confirme sua conta Steam.");
    }
}
