namespace Tournaments.Application.Common.Validation;

internal static class TournamentInputRules
{
    public const int TeamNameMinLength = 2;
    public const int TeamNameMaxLength = 40;
    public const int TournamentNameMinLength = 3;
    public const int TournamentNameMaxLength = 60;
    public const int DraftPlayerNameMinLength = 2;
    public const int DraftPlayerNameMaxLength = 32;
    public const int ExternalUserIdMaxLength = 64;
    public const int PreferredRoleMaxLength = 32;
    public const int UrlMaxLength = 500;
    public const int ReasonMaxLength = 300;

    /// <summary>
    /// Letras (incluindo acentos PT-BR), números, espaço, '-', '_', '.', '[' e ']'.
    /// Bloqueia emojis, caracteres de controle/invisíveis e alfabetos não-latinos.
    /// </summary>
    public const string TeamAndTournamentNamePattern = @"^[a-zA-Z0-9À-ÖØ-öø-ÿ\s._\[\]-]+$";

    /// <summary>
    /// Letras (incluindo acentos PT-BR), números, espaço, '-', '_' e '.'.
    /// </summary>
    public const string DraftPlayerNamePattern = @"^[a-zA-Z0-9À-ÖØ-öø-ÿ\s._-]+$";

    /// <summary>
    /// Texto seguro em português/ASCII para motivos e mensagens administrativas.
    /// </summary>
    public const string SafeReasonPattern = @"^[a-zA-Z0-9À-ÖØ-öø-ÿ\s.,;:!?()\[\]'""/_-]+$";

    public static bool IsValidBannerUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return true;
        }

        var trimmed = url.Trim();
        if (trimmed.Length > UrlMaxLength ||
            trimmed.Any(c => char.IsControl(c) || char.IsWhiteSpace(c)) ||
            trimmed.Contains("..", StringComparison.Ordinal) ||
            trimmed.Contains('\\') ||
            trimmed.Contains('?') ||
            trimmed.Contains('#'))
        {
            return false;
        }

        const string prefix = "/uploads/banners/";
        if (!trimmed.StartsWith(prefix, StringComparison.Ordinal))
        {
            return false;
        }

        var fileName = trimmed[prefix.Length..];
        return !string.IsNullOrEmpty(fileName) && !fileName.Contains('/');
    }

    public static bool IsValidHttpOrBannerUrl(string? url, bool allowRelativeBannerPath = false)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return true;
        }

        var trimmed = url.Trim();
        if (trimmed.Length > UrlMaxLength)
        {
            return false;
        }

        if (allowRelativeBannerPath &&
            trimmed.StartsWith("/banners/", StringComparison.OrdinalIgnoreCase) &&
            !trimmed.Any(c => char.IsControl(c) || char.IsWhiteSpace(c)))
        {
            return true;
        }

        return Uri.TryCreate(trimmed, UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
    }
}
