using System.Security.Claims;
using Asp.Versioning;
using Identity.Application.Features.Members.GetMemberByDisplayName;
using Identity.Application.Features.Members.GetMemberById;
using Identity.Contracts.Members;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Tournaments.Application.Features.Players.GetPlayerMatches;
using Tournaments.Application.Features.Players.GetPlayerStats;
using Tournaments.Application.Features.Players.GetPlayerTitles;
using Tournaments.Contracts.Players;

namespace TournamentCreator.WebApi.Controllers.v1;

[ApiController]
[ApiVersion("1.0")]
[Authorize]
[Route("api/v{version:apiVersion}/players")]
public class PlayersController : ControllerBase
{
    private readonly ISender _sender;

    public PlayersController(ISender sender)
    {
        _sender = sender;
    }

    [HttpGet("me/stats")]
    public async Task<ActionResult<PlayerStatsDto>> GetMyStats(
        [FromQuery] Guid? tournamentId,
        CancellationToken ct)
    {
        var resolved = await ResolveSelfAsync(ct);
        if (resolved is null)
        {
            return Unauthorized();
        }

        var (playerId, profile) = resolved.Value;
        return Ok(await _sender.Send(new GetPlayerStatsQuery(playerId, profile, tournamentId), ct));
    }

    [HttpGet("{nick}/stats")]
    public async Task<ActionResult<PlayerStatsDto>> GetStats(
        string nick,
        [FromQuery] Guid? tournamentId,
        CancellationToken ct)
    {
        var resolved = await ResolveByNickAsync(nick, ct);
        if (resolved is null)
        {
            return PlayerNotFound(nick);
        }

        var (playerId, profile) = resolved.Value;
        return Ok(await _sender.Send(new GetPlayerStatsQuery(playerId, profile, tournamentId), ct));
    }

    [HttpGet("me/titles")]
    public async Task<ActionResult<PlayerTitlesDto>> GetMyTitles(CancellationToken ct)
    {
        var resolved = await ResolveSelfAsync(ct);
        if (resolved is null)
        {
            return Unauthorized();
        }

        var (playerId, profile) = resolved.Value;
        return Ok(await _sender.Send(new GetPlayerTitlesQuery(playerId, profile.SteamId), ct));
    }

    [HttpGet("{nick}/titles")]
    public async Task<ActionResult<PlayerTitlesDto>> GetTitles(string nick, CancellationToken ct)
    {
        var resolved = await ResolveByNickAsync(nick, ct);
        if (resolved is null)
        {
            return PlayerNotFound(nick);
        }

        var (playerId, profile) = resolved.Value;
        return Ok(await _sender.Send(new GetPlayerTitlesQuery(playerId, profile.SteamId), ct));
    }

    [HttpGet("me/matches")]
    public async Task<ActionResult<PlayerMatchesPageDto>> GetMyMatches(
        [FromQuery] Guid? tournamentId,
        [FromQuery] int? heroId,
        [FromQuery] string? result,
        [FromQuery] bool includeWalkovers = false,
        [FromQuery] bool includeManual = false,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 15,
        CancellationToken ct = default)
    {
        var resolved = await ResolveSelfAsync(ct);
        if (resolved is null)
        {
            return Unauthorized();
        }

        var (playerId, profile) = resolved.Value;
        return Ok(await _sender.Send(new GetPlayerMatchesQuery(
            playerId,
            profile.SteamId,
            tournamentId,
            heroId,
            result,
            includeWalkovers,
            includeManual,
            page,
            pageSize), ct));
    }

    [HttpGet("{nick}/matches")]
    public async Task<ActionResult<PlayerMatchesPageDto>> GetMatches(
        string nick,
        [FromQuery] Guid? tournamentId,
        [FromQuery] int? heroId,
        [FromQuery] string? result,
        [FromQuery] bool includeWalkovers = false,
        [FromQuery] bool includeManual = false,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 15,
        CancellationToken ct = default)
    {
        var resolved = await ResolveByNickAsync(nick, ct);
        if (resolved is null)
        {
            return PlayerNotFound(nick);
        }

        var (playerId, profile) = resolved.Value;
        return Ok(await _sender.Send(new GetPlayerMatchesQuery(
            playerId,
            profile.SteamId,
            tournamentId,
            heroId,
            result,
            includeWalkovers,
            includeManual,
            page,
            pageSize), ct));
    }

    private async Task<(Guid PlayerId, PlayerProfileSummaryDto Profile)?> ResolveByNickAsync(
        string nick,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(nick))
        {
            return null;
        }

        var trimmedNick = nick?.Trim();
        if (string.IsNullOrWhiteSpace(trimmedNick)
            || trimmedNick.Length is < 2 or > 100
            || trimmedNick.Any(char.IsControl)
            || Guid.TryParse(trimmedNick, out _))
        {
            return null;
        }

        var memberResult = await _sender.Send(new GetMemberByDisplayNameQuery(trimmedNick), ct);
        if (memberResult.IsFailure || !memberResult.Value.IsActive)
        {
            return null;
        }

        return (memberResult.Value.UserId, ToProfileSummary(memberResult.Value));
    }

    private async Task<(Guid PlayerId, PlayerProfileSummaryDto Profile)?> ResolveSelfAsync(CancellationToken ct)
    {
        var claim = User?.FindFirst(ClaimTypes.NameIdentifier)?.Value
            ?? User?.FindFirst("sub")?.Value;

        if (!Guid.TryParse(claim, out var userId) || userId == Guid.Empty)
        {
            return null;
        }

        var memberResult = await _sender.Send(new GetMemberByIdQuery(userId), ct);
        if (memberResult.IsFailure || !memberResult.Value.IsActive)
        {
            return null;
        }

        return (memberResult.Value.UserId, ToProfileSummary(memberResult.Value));
    }

    private static PlayerProfileSummaryDto ToProfileSummary(MemberDto member) => new(
        member.DisplayName,
        member.PersonaName,
        member.AvatarUrl,
        member.SteamId,
        member.SteamProfileUrl,
        member.DotaFriendId,
        member.RankTier,
        member.LeaderboardRank,
        member.Roles,
        member.PreferredRole,
        member.TwitchLogin,
        member.TwitchChannelUrl);

    private NotFoundObjectResult PlayerNotFound(string nick) => NotFound(new ProblemDetails
    {
        Status = StatusCodes.Status404NotFound,
        Title = "Jogador Não Encontrado",
        Detail = $"O jogador '{nick}' não foi encontrado ou está desativado."
    });
}
