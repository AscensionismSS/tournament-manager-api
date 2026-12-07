using BuildingBlocks.Domain;
using Identity.Contracts.Members;
using MediatR;

namespace Identity.Application.Features.Members.GetAdminMemberById;

public record GetAdminMemberByIdQuery(Guid UserId) : IRequest<Result<AdminMemberDto>>;
