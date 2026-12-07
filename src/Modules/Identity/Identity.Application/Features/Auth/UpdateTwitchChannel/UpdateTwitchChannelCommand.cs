using BuildingBlocks.Domain;
using Identity.Contracts.Auth;
using MediatR;

namespace Identity.Application.Features.Auth.UpdateTwitchChannel;

public record UpdateTwitchChannelCommand(string? Channel, bool? ShowInTsurusLive = null) : IRequest<Result<TwitchLinkStatusDto>>;
