namespace TournamentCreator.WebApi.Controllers.v1.Requests;

public record LogoutApiRequest(string? RefreshToken = null);
