using BuildingBlocks.Domain;
using Identity.Contracts.Members;
using MediatR;

namespace Identity.Application.Features.Members.GetPublicMembers;

public record GetPublicMembersQuery(
    string? Search = null,
    string? Role = null,
    bool? HasSteam = null
) : IRequest<Result<IReadOnlyList<PublicMemberDto>>>;
