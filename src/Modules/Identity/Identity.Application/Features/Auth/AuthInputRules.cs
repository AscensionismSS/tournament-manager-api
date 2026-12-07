namespace Identity.Application.Features.Auth;

internal static class AuthInputRules
{
    public const int PasswordMinLength = 8;
    public const int PasswordMaxLength = 24;
    public const int ReasonMaxLength = 300;
    public const int SearchMaxLength = 100;

    /// <summary>
    /// ASCII imprimível sem espaços (0x21 '!' até 0x7E '~'): bloqueia espaços, emojis,
    /// caracteres de controle/invisíveis e alfabetos fora do ASCII padrão.
    /// </summary>
    public const string AsciiPrintableNoSpacesPattern = @"^[\x21-\x7E]+$";

    /// <summary>
    /// Texto seguro em português/ASCII (letras com acentos PT-BR, números, espaços e pontuação comum),
    /// bloqueando emojis, caracteres de controle/invisíveis e outros alfabetos.
    /// </summary>
    public const string SafeReasonPattern = @"^[a-zA-Z0-9À-ÖØ-öø-ÿ\s.,;:!?()\[\]'""/_-]+$";
}
