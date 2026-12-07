using BuildingBlocks.Domain;
using Identity.Contracts.Members;
using MediatR;

namespace Identity.Application.Features.Members.GetAdminMembers;

public record GetAdminMembersQuery(
    string? Search = null,
    string? Role = null,
    bool? HasSteam = null,
    bool? IsActive = null
) : IRequest<Result<IReadOnlyList<AdminMemberDto>>>;
