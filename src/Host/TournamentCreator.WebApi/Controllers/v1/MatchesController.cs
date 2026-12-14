using Asp.Versioning;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using TournamentCreator.WebApi.Controllers.v1.Requests;
using TournamentCreator.WebApi.Services;
using Tournaments.Application.Features.Matches.ApprovePendingReplaySubmission;
using Tournaments.Application.Features.Matches.GetMatchById;
using Tournaments.Application.Features.Matches.GetPendingReplaySubmissions;
using Tournaments.Application.Features.Matches.RecordManualResult;
using Tournaments.Application.Features.Matches.RecordReplayResult;
using Tournaments.Application.Features.Matches.RecordWalkover;
using Tournaments.Application.Features.Matches.RejectPendingReplaySubmission;
using Tournaments.Application.Features.Matches.RemoveLastGame;
using Tournaments.Application.Features.Matches.RollbackMatchSeries;
using Tournaments.Application.Features.Matches.UpdateGameResult;
using Tournaments.Application.Features.Matches.UpdateGameWalkover;
using Tournaments.Application.Features.Matches.UploadMatchReplay;
using Tournaments.Contracts.Common;
using Tournaments.Contracts.Matches;
using Tournaments.Contracts.Replay;
using Tournaments.Domain.Enums;

namespace TournamentCreator.WebApi.Controllers.v1;

[ApiController]
[ApiVersion("1.0")]
[Authorize]
[Route("api/v{version:apiVersion}/matches")]
public class MatchesController : ControllerBase
{
    private readonly ISender _sender;

    public MatchesController(ISender sender)
    {
        _sender = sender;
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<MatchSeriesDto>> GetById(Guid id, CancellationToken ct)
    {
        var series = await _sender.Send(new GetMatchByIdQuery(id), ct);
        if (series == null)
        {
            return NotFound(new ProblemDetails
            {
                Status = StatusCodes.Status404NotFound,
                Title = "Partida Não Encontrada",
                Detail = $"A série de partida '{id}' não foi encontrada ou foi removida."
            });
        }

        return Ok(series);
    }

    [Authorize(Roles = "TournamentAdmin,SuperAdmin")]
    [HttpGet("pending-submissions")]
    public async Task<ActionResult<IReadOnlyList<PendingReplaySubmissionDto>>> GetPendingSubmissions(
        [FromQuery] Guid? tournamentId,
        [FromQuery] PendingSubmissionStatus? status = PendingSubmissionStatus.Pending,
        CancellationToken ct = default)
    {
        return Ok(await _sender.Send(new GetPendingReplaySubmissionsQuery(tournamentId, status), ct));
    }

    [Authorize(Roles = "TournamentAdmin,SuperAdmin")]
    [HttpPost("pending-submissions/{submissionId:guid}/approve")]
    public async Task<ActionResult<ActionMessageDto>> ApprovePendingSubmission(
        Guid submissionId,
        CancellationToken ct)
    {
        var (callerId, _) = ResolveCallerIdentity();
        if (!callerId.HasValue || callerId.Value == Guid.Empty)
            return Unauthorized();

        return Ok(await _sender.Send(new ApprovePendingReplaySubmissionCommand(submissionId, callerId.Value), ct));
    }

    [Authorize(Roles = "TournamentAdmin,SuperAdmin")]
    [HttpPost("pending-submissions/{submissionId:guid}/reject")]
    public async Task<ActionResult<ActionMessageDto>> RejectPendingSubmission(
        Guid submissionId,
        [FromBody(EmptyBodyBehavior = Microsoft.AspNetCore.Mvc.ModelBinding.EmptyBodyBehavior.Allow)] RejectPendingSubmissionRequest? request,
        CancellationToken ct)
    {
        var (callerId, _) = ResolveCallerIdentity();
        if (!callerId.HasValue || callerId.Value == Guid.Empty)
            return Unauthorized();

        return Ok(await _sender.Send(new RejectPendingReplaySubmissionCommand(submissionId, callerId.Value, request?.Reason), ct));
    }

    [Authorize(Roles = "TournamentAdmin,SuperAdmin")]
    [HttpPost("result/replay-ingest")]
    [HttpPost("{id:guid}/replay/result")]
    public async Task<IActionResult> IngestReplayResult(
        [FromRoute] Guid? id,
        [FromBody] MatchResultIngestionDto ingestionDto,
        CancellationToken ct)
    {
        var effectiveDto = id.HasValue && id.Value != Guid.Empty && ingestionDto.MatchSeriesId == Guid.Empty
            ? ingestionDto with { MatchSeriesId = id.Value }
            : ingestionDto;

        var cmd = new RecordReplayResultCommand(effectiveDto);
        await _sender.Send(cmd, ct);
        return Ok(new ActionMessageDto("Estatísticas ricas do Replay Parser processadas com sucesso."));
    }

    [Authorize(Roles = "TournamentAdmin,SuperAdmin")]
    [HttpPost("{id:guid}/result/manual")]
    public async Task<ActionResult<ActionMessageDto>> RecordManualResult(
        Guid id,
        [FromBody] RecordManualResultRequest request,
        CancellationToken ct)
    {
        var cmd = new RecordManualResultCommand(
            id,
            request.WinnerTeamId,
            request.DurationSeconds,
            request.TeamAKills,
            request.TeamBKills,
            request.FirstPickTeamId,
            request.TeamABanHeroIds,
            request.TeamBBanHeroIds,
            request.DotaMatchId,
            request.GameNumber);

        await _sender.Send(cmd, ct);
        return Ok(new ActionMessageDto("Resultado manual registrado com sucesso."));
    }

    [Authorize(Roles = "TournamentAdmin,SuperAdmin")]
    [HttpPost("{id:guid}/result/walkover")]
    public async Task<ActionResult<ActionMessageDto>> RecordWalkover(
        Guid id,
        [FromBody] RecordWalkoverRequest request,
        CancellationToken ct)
    {
        var cmd = new RecordWalkoverCommand(id, request.WinnerTeamId);
        await _sender.Send(cmd, ct);
        return Ok(new ActionMessageDto("W.O. aplicado com penalidade estatística neutra computada."));
    }

    [Authorize(Roles = "TournamentAdmin,SuperAdmin")]
    [HttpPost("{id:guid}/rollback")]
    public async Task<ActionResult<ActionMessageDto>> Rollback(
        Guid id,
        CancellationToken ct)
    {
        var cmd = new RollbackMatchSeriesCommand(id);
        await _sender.Send(cmd, ct);
        return Ok(new ActionMessageDto("Resultado da série revertido com sucesso."));
    }

    [Authorize(Roles = "TournamentAdmin,SuperAdmin")]
    [HttpPost("{id:guid}/games/remove-last")]
    [HttpPost("{id:guid}/games/last")]
    [HttpDelete("{id:guid}/games/last")]
    public async Task<ActionResult<ActionMessageDto>> RemoveLastGame(
        Guid id,
        CancellationToken ct)
    {
        var cmd = new RemoveLastGameCommand(id);
        await _sender.Send(cmd, ct);
        return Ok(new ActionMessageDto("Último mapa da série desfeito com sucesso."));
    }

    [Authorize(Roles = "TournamentAdmin,SuperAdmin")]
    [HttpPut("{id:guid}/games/{gameNumber:int}/walkover")]
    [HttpPost("{id:guid}/games/{gameNumber:int}/walkover")]
    public async Task<ActionResult<ActionMessageDto>> UpdateGameWalkover(
        Guid id,
        int gameNumber,
        [FromBody] RecordWalkoverRequest request,
        CancellationToken ct)
    {
        if (request == null || request.WinnerTeamId == Guid.Empty)
        {
            return BadRequest(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Dados Inválidos",
                Detail = "O time vencedor do W.O. é obrigatório."
            });
        }

        var cmd = new UpdateGameWalkoverCommand(id, gameNumber, request.WinnerTeamId);
        await _sender.Send(cmd, ct);
        return Ok(new ActionMessageDto($"W.O. aplicado com sucesso ao jogo #{gameNumber}."));
    }

    [Authorize(Roles = "TournamentAdmin,SuperAdmin")]
    [HttpPut("{id:guid}/games/{gameNumber:int}")]
    [HttpPost("{id:guid}/games/{gameNumber:int}")]
    public async Task<ActionResult<ActionMessageDto>> UpdateGameResult(
        Guid id,
        int gameNumber,
        [FromBody] UpdateGameResultRequest request,
        CancellationToken ct)
    {
        var cmd = new UpdateGameResultCommand(
            id,
            gameNumber,
            request.WinnerTeamId,
            request.DurationSeconds,
            request.TeamAKills,
            request.TeamBKills,
            request.FirstPickTeamId,
            request.TeamABanHeroIds,
            request.TeamBBanHeroIds,
            request.DotaMatchId);

        await _sender.Send(cmd, ct);
        return Ok(new ActionMessageDto($"Dados do jogo #{gameNumber} atualizados com sucesso."));
    }

    [Authorize]
    [EnableRateLimiting(ProductionSecurityValidator.RateLimitPolicyUploadStrict)]
    [HttpPost("{id:guid}/upload-replay")]
    [HttpPost("{id:guid}/replay")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(350 * 1024 * 1024)] // 350 MB
    [RequestFormLimits(MultipartBodyLengthLimit = 350 * 1024 * 1024)] // 350 MB
    public Task<ActionResult<UploadMatchReplayResult>> UploadReplay(
        Guid id,
        IFormFile replayFile,
        [FromQuery] int? gameNumber,
        CancellationToken ct)
    {
        if (!gameNumber.HasValue && Request?.HasFormContentType == true && Request.Form.TryGetValue("gameNumber", out var formGn) && int.TryParse(formGn, out var parsedGn))
        {
            gameNumber = parsedGn;
        }

        return ExecuteReplayUploadAsync(id, replayFile, gameNumber, ct);
    }

    [Authorize]
    [EnableRateLimiting(ProductionSecurityValidator.RateLimitPolicyUploadStrict)]
    [HttpPut("{id:guid}/games/{gameNumber:int}/replay")]
    [HttpPost("{id:guid}/games/{gameNumber:int}/replay")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(350 * 1024 * 1024)] // 350 MB
    [RequestFormLimits(MultipartBodyLengthLimit = 350 * 1024 * 1024)] // 350 MB
    public Task<ActionResult<UploadMatchReplayResult>> UploadGameReplay(
        Guid id,
        int gameNumber,
        IFormFile replayFile,
        CancellationToken ct)
        => ExecuteReplayUploadAsync(id, replayFile, gameNumber, ct);

    private async Task<ActionResult<UploadMatchReplayResult>> ExecuteReplayUploadAsync(
        Guid matchId,
        IFormFile? replayFile,
        int? gameNumber,
        CancellationToken ct)
    {
        if (replayFile == null || replayFile.Length == 0)
        {
            return BadRequest(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Arquivo Inválido",
                Detail = "O arquivo de replay (.dem) não foi fornecido."
            });
        }

        var (callerId, isAdmin) = ResolveCallerIdentity();
        await using var stream = replayFile.OpenReadStream();
        var cmd = new UploadMatchReplayCommand(matchId, stream, replayFile.FileName, callerId, gameNumber, isAdmin);
        return Ok(await _sender.Send(cmd, ct));
    }

    private (Guid? userId, bool isAdmin) ResolveCallerIdentity()
    {
        var isAdmin = User?.IsInRole("TournamentAdmin") == true || User?.IsInRole("SuperAdmin") == true;
        var claimId = User?.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value
            ?? User?.FindFirst("sub")?.Value;

        return Guid.TryParse(claimId, out var parsedClaimId)
            ? (parsedClaimId, isAdmin)
            : (null, isAdmin);
    }
}
