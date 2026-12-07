using Microsoft.AspNetCore.Http;

namespace Identity.Infrastructure.Security;

/// <summary>
/// Extrator dedicado (SRP) de token JWT via Query String (?access_token=)
/// restrito exclusivamente a transportes em tempo real que não suportam headers HTTP customizados no navegador:
/// 1. Rotas SignalR (/hubs/...)
/// 2. Rotas Server-Sent Events GET (/api/v1/tournaments/events e /api/v1/tournaments/{id}/events)
/// </summary>
public static class JwtQueryTokenExtractor
{
    public static bool TryExtractRealtimeToken(HttpRequest request, out string token)
    {
        token = string.Empty;

        var rawToken = request.Query["access_token"].ToString();
        if (string.IsNullOrWhiteSpace(rawToken))
        {
            return false;
        }

        var path = request.Path;
        if (IsSignalRHubPath(path) || IsAllowedSseStreamRequest(request.Method, path))
        {
            token = rawToken.Trim();
            return token.Length > 0;
        }

        return false;
    }

    public static bool IsSignalRHubPath(PathString path) =>
        path.StartsWithSegments("/hubs", StringComparison.OrdinalIgnoreCase);

    public static bool IsAllowedSseStreamRequest(string method, PathString path)
    {
        if (!HttpMethods.IsGet(method))
        {
            return false;
        }

        var value = path.Value;
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        // Aceita apenas /api/v{ver}/tournaments/events ou /api/v{ver}/tournaments/{guid}/events
        var segments = value.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length == 4 &&
            string.Equals(segments[0], "api", StringComparison.OrdinalIgnoreCase) &&
            IsVersionSegment(segments[1]) &&
            string.Equals(segments[2], "tournaments", StringComparison.OrdinalIgnoreCase) &&
            string.Equals(segments[3], "events", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (segments.Length == 5 &&
            string.Equals(segments[0], "api", StringComparison.OrdinalIgnoreCase) &&
            IsVersionSegment(segments[1]) &&
            string.Equals(segments[2], "tournaments", StringComparison.OrdinalIgnoreCase) &&
            Guid.TryParse(segments[3], out var tournamentId) &&
            tournamentId != Guid.Empty &&
            string.Equals(segments[4], "events", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return false;
    }

    private static bool IsVersionSegment(string segment) =>
        segment.Length >= 2
        && (segment[0] == 'v' || segment[0] == 'V')
        && segment[1..].All(char.IsDigit);
}
