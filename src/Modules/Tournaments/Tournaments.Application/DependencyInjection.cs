using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using Tournaments.Application.Common.Behaviors;

namespace Tournaments.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddTournamentsApplication(this IServiceCollection services)
    {
        bool hasValidationBehavior = services.Any(d =>
            d.ServiceType == typeof(MediatR.IPipelineBehavior<,>) &&
            d.ImplementationType is { Name: "ValidationBehavior`2" });

        services.AddMediatR(cfg =>
        {
            cfg.RegisterServicesFromAssembly(typeof(DependencyInjection).Assembly);
            if (!hasValidationBehavior)
            {
                cfg.AddOpenBehavior(typeof(ValidationBehavior<,>));
            }
        });

        services.AddValidatorsFromAssembly(typeof(DependencyInjection).Assembly);

        services.AddScoped<Tournaments.Application.Common.Interfaces.IBracketProgressionService, Tournaments.Application.Common.Services.BracketProgressionService>();
        services.AddScoped<Tournaments.Application.Features.Matches.UploadMatchReplay.IReplayValidationService, Tournaments.Application.Features.Matches.UploadMatchReplay.ReplayValidationService>();
        services.AddScoped<Tournaments.Application.Features.Matches.UploadMatchReplay.IReplayRosterMatcherService, Tournaments.Application.Features.Matches.UploadMatchReplay.ReplayRosterMatcherService>();
        services.AddScoped<Tournaments.Application.Features.Players.Services.IPlayerParticipationResolver, Tournaments.Application.Features.Players.Services.PlayerParticipationResolver>();
        services.AddScoped<Tournaments.Application.Features.Players.Services.IPlayerStatsAggregator, Tournaments.Application.Features.Players.Services.PlayerStatsAggregator>();
        services.AddScoped<Tournaments.Application.Features.Tournaments.Services.ITournamentAwardsGenerator, Tournaments.Application.Features.Tournaments.Services.TournamentAwardsGenerator>();

        return services;
    }
}
