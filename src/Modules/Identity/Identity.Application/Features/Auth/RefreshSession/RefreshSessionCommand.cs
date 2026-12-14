using BuildingBlocks.Domain;
using Identity.Contracts.Auth;
using MediatR;

namespace Identity.Application.Features.Auth.RefreshSession;

public record RefreshSessionCommand(string RefreshToken) : IRequest<Result<AuthSessionDto>>;
