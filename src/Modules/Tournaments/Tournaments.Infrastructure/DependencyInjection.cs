using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Tournaments.Application.Common.Interfaces;
using Tournaments.Domain.Repositories;
using Tournaments.Infrastructure.Persistence;
using Tournaments.Infrastructure.Repositories;

namespace Tournaments.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddTournamentsInfrastructure(
        this IServiceCollection services,
        IConfiguration? configuration = null)
    {
        services.AddDbContext<TournamentDbContext>((sp, options) =>
        {
            var resolvedConfig = sp.GetService<IConfiguration>() ?? configuration;
            var connectionString = resolvedConfig?.GetConnectionString("TournamentsDatabase");

            if (string.IsNullOrWhiteSpace(connectionString))
            {
                var env = sp.GetService<IHostEnvironment>();
                if (env is not null && !env.IsDevelopment())
                {
                    throw new InvalidOperationException(
                        "Segurança Crítica: 'ConnectionStrings:TournamentsDatabase' deve ser configurada explicitamente em Produção.");
                }

                connectionString = "Host=localhost;Database=TournamentEngineDb;Username=postgres";
            }

            options.UseNpgsql(
                connectionString,
                npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory_Tournaments"));
        });

        services.AddScoped<IUnitOfWork, EfTournamentUnitOfWork>();
        services.AddScoped<ITournamentRepository, EfTournamentRepository>();
        services.AddScoped<IDraftSessionRepository, EfDraftSessionRepository>();
        services.AddScoped<IMatchSeriesRepository, EfMatchSeriesRepository>();
        services.AddScoped<ISystemSecuritySettingsRepository, EfSystemSecuritySettingsRepository>();
        services.AddSingleton<Tournaments.Application.Common.Interfaces.IDotaReplayParserService, Tournaments.Infrastructure.ReplayParsing.GoCliReplayParserService>();
        services.AddScoped<Tournaments.Application.Common.Interfaces.IFileStorageService, Tournaments.Infrastructure.Services.LocalFileStorageService>();

        services.AddMemoryCache();
        services.AddOptions<Tournaments.Infrastructure.ExternalServices.PandaScore.PandaScoreOptions>()
            .Configure<IConfiguration>((opt, config) =>
            {
                config.GetSection(Tournaments.Infrastructure.ExternalServices.PandaScore.PandaScoreOptions.SectionName).Bind(opt);
                if (string.IsNullOrWhiteSpace(opt.ApiKey))
                {
                    opt.ApiKey = config["PANDASCORE_API_KEY"] ?? string.Empty;
                }
            });
        services.AddHttpClient<Tournaments.Application.Common.Interfaces.IProMatchesService, Tournaments.Infrastructure.ExternalServices.PandaScore.PandaScoreProMatchesService>(client =>
        {
            client.Timeout = TimeSpan.FromSeconds(10);
            client.DefaultRequestHeaders.Add("User-Agent", "TournamentCreator/1.0");
        });

        return services;
    }
}
