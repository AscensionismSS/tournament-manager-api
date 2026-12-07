using Asp.Versioning;
using Identity.Application.Features.Members.GetAdminMemberById;
using Identity.Application.Features.Members.GetAdminMembers;
using Identity.Application.Features.Members.GetPublicMemberById;
using Identity.Application.Features.Members.GetPublicMembers;
using Identity.Application.Features.Members.UpdateMemberStatus;
using Identity.Contracts.Members;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TournamentCreator.WebApi.Extensions;

namespace TournamentCreator.WebApi.Controllers.v1;

[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/users")]
[Route("api/v{version:apiVersion}/members")]
public class UsersController : ControllerBase
{
    private readonly ISender _sender;

    public UsersController(ISender sender)
    {
        _sender = sender;
    }

    /// <summary>
    /// Lista os membros ativos da plataforma no diretório público competitivo (sem dados administrativos ou sensíveis).
    /// </summary>
    [Authorize]
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<PublicMemberDto>>> GetPublicMembers(
        [FromQuery] string? search,
        [FromQuery] string? role,
        [FromQuery] bool? hasSteam,
        CancellationToken ct)
    {
        var result = await _sender.Send(new GetPublicMembersQuery(search, role, hasSteam), ct);
        return result.ToActionResult("Erro ao listar membros");
    }

    /// <summary>
    /// Obtém o perfil competitivo público de um membro ativo pelo identificador único.
    /// </summary>
    [Authorize]
    [HttpGet("{id:guid}")]
    public async Task<ActionResult<PublicMemberDto>> GetPublicMemberById(Guid id, CancellationToken ct)
    {
        var result = await _sender.Send(new GetPublicMemberByIdQuery(id), ct);
        return result.ToActionResult("Membro Não Encontrado", StatusCodes.Status404NotFound);
    }

    /// <summary>
    /// Lista todos os membros da plataforma no contexto administrativo (com e-mail mascarado, status e elegibilidade).
    /// </summary>
    [Authorize(Roles = "TournamentAdmin,SuperAdmin")]
    [HttpGet("/api/v{version:apiVersion}/admin/members")]
    public async Task<ActionResult<IReadOnlyList<AdminMemberDto>>> GetAdminMembers(
        [FromQuery] string? search,
        [FromQuery] string? role,
        [FromQuery] bool? hasSteam,
        [FromQuery] bool? isActive,
        CancellationToken ct)
    {
        var result = await _sender.Send(new GetAdminMembersQuery(search, role, hasSteam, isActive), ct);
        return result.ToActionResult("Erro ao listar membros");
    }

    /// <summary>
    /// Obtém os dados administrativos de um membro pelo identificador único.
    /// </summary>
    [Authorize(Roles = "TournamentAdmin,SuperAdmin")]
    [HttpGet("/api/v{version:apiVersion}/admin/members/{id:guid}")]
    public async Task<ActionResult<AdminMemberDto>> GetAdminMemberById(Guid id, CancellationToken ct)
    {
        var result = await _sender.Send(new GetAdminMemberByIdQuery(id), ct);
        return result.ToActionResult("Membro Não Encontrado", StatusCodes.Status404NotFound);
    }

    /// <summary>
    /// Altera o status de ativação da conta de um membro (Ativo / Inativo) e retorna apenas o resultado da mutação.
    /// </summary>
    [Authorize(Roles = "TournamentAdmin,SuperAdmin")]
    [HttpPatch("{id:guid}/status")]
    [HttpPatch("/api/v{version:apiVersion}/admin/members/{id:guid}/status")]
    public async Task<ActionResult<MemberStatusUpdatedDto>> UpdateStatus(
        Guid id,
        [FromBody] UpdateMemberStatusApiRequest request,
        CancellationToken ct)
    {
        var result = await _sender.Send(new UpdateMemberStatusCommand(
            id,
            request.IsActive,
            request.Reason), ct);
        return result.ToActionResult("Falha ao Atualizar Status do Membro");
    }
}

public record UpdateMemberStatusApiRequest(bool IsActive, string? Reason = null);
