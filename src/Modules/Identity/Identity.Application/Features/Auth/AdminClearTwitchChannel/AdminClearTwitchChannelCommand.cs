using BuildingBlocks.Domain;
using Identity.Contracts.Auth;
using MediatR;

namespace Identity.Application.Features.Auth.AdminClearTwitchChannel;

public record AdminClearTwitchChannelCommand(Guid TargetUserId) : IRequest<Result<TwitchLinkStatusDto>>;
