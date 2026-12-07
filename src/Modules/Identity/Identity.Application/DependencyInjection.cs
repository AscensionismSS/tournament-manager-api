using FluentValidation;
using Identity.Application.Common.Behaviors;
using Microsoft.Extensions.DependencyInjection;

namespace Identity.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddIdentityApplication(this IServiceCollection services)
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

        return services;
    }
}
