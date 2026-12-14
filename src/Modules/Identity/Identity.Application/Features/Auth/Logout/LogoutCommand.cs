using BuildingBlocks.Domain;
using Identity.Contracts.Auth;
using MediatR;

namespace Identity.Application.Features.Auth.Logout;

public record LogoutCommand(string? RefreshToken, bool RevokeAllSessions = false) : IRequest<Result<LogoutResponseDto>>;
