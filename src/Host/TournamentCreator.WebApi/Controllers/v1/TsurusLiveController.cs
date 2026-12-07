using Asp.Versioning;
using Identity.Application.Features.TsurusLive.GetTsurusLiveOverview;
using Identity.Contracts.TsurusLive;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace TournamentCreator.WebApi.Controllers.v1;

[ApiController]
[ApiVersion("1.0")]
[Authorize]
[Route("api/v{version:apiVersion}/live")]
public class TsurusLiveController : ControllerBase
{
    private readonly ISender _sender;

    public TsurusLiveController(ISender sender)
    {
        _sender = sender;
    }

    /// <summary>
    /// Retorna os streamers da comunidade Tsurus (sub-abas Live Now e Streamers)
    /// reutilizando o perfil competitivo do Dota 2, link da Twitch e status ao vivo.
    /// </summary>
    [HttpGet]
    [HttpGet("overview")]
    public async Task<ActionResult<TsurusLiveOverviewDto>> GetOverview(CancellationToken ct)
    {
        var overview = await _sender.Send(new GetTsurusLiveOverviewQuery(), ct);
        return Ok(overview);
    }
}
