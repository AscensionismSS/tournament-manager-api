using System.Security.Claims;

namespace TournamentCreator.WebApi.Extensions;

public static class ClaimsPrincipalExtensions
{
    public static string? GetUserIdString(this ClaimsPrincipal? user) =>
        user?.FindFirst(ClaimTypes.NameIdentifier)?.Value
        ?? user?.FindFirst("sub")?.Value;

    public static Guid? GetUserId(this ClaimsPrincipal? user)
    {
        var raw = user.GetUserIdString();
        return Guid.TryParse(raw, out var id) && id != Guid.Empty ? id : null;
    }

    public static bool IsTournamentOrSuperAdmin(this ClaimsPrincipal? user) =>
        user?.IsInRole("TournamentAdmin") == true || user?.IsInRole("SuperAdmin") == true;
}
