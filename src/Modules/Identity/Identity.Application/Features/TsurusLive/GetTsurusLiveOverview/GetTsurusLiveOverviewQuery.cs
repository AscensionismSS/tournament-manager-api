using Identity.Contracts.TsurusLive;
using MediatR;

namespace Identity.Application.Features.TsurusLive.GetTsurusLiveOverview;

public record GetTsurusLiveOverviewQuery : IRequest<TsurusLiveOverviewDto>;
