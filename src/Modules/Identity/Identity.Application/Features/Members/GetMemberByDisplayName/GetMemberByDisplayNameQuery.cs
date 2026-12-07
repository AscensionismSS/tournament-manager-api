using BuildingBlocks.Domain;
using Identity.Contracts.Members;
using MediatR;

namespace Identity.Application.Features.Members.GetMemberByDisplayName;

public record GetMemberByDisplayNameQuery(string DisplayName) : IRequest<Result<MemberDto>>;
