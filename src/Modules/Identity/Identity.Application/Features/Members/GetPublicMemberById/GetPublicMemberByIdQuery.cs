using BuildingBlocks.Domain;
using Identity.Contracts.Members;
using MediatR;

namespace Identity.Application.Features.Members.GetPublicMemberById;

public record GetPublicMemberByIdQuery(Guid UserId) : IRequest<Result<PublicMemberDto>>;
