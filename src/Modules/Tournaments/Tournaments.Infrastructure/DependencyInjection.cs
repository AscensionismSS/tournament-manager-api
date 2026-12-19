using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Tournaments.Application.Common.Interfaces;
using Tournaments.Domain.Repositories;
using Tournaments.Infrastructure.Persistence;
using Tournaments.Infrastructure.Repositories;
using Tournaments.Infrastructure.Services;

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
        services.AddScoped<IPendingReplaySubmissionRepository, EfPendingReplaySubmissionRepository>();
        services.AddScoped<ISystemSecuritySettingsRepository, EfSystemSecuritySettingsRepository>();
        services.AddScoped<ITournamentPlayerAwardRepository, EfTournamentPlayerAwardRepository>();
        services.AddSingleton<Tournaments.Application.Common.Interfaces.IDotaReplayParserService, Tournaments.Infrastructure.ReplayParsing.GoCliReplayParserService>();

        services.AddOptions<FileStorageOptions>()
            .Configure<IServiceProvider>((opt, sp) =>
            {
                var resolvedConfig = sp.GetService<IConfiguration>() ?? configuration;
                resolvedConfig?.GetSection(FileStorageOptions.SectionName).Bind(opt);

                if (string.IsNullOrWhiteSpace(opt.Endpoint))
                    opt.Endpoint = resolvedConfig?["R2_ENDPOINT"] ?? string.Empty;
                if (string.IsNullOrWhiteSpace(opt.BucketName))
                    opt.BucketName = resolvedConfig?["R2_BUCKET_NAME"] ?? string.Empty;
                if (string.IsNullOrWhiteSpace(opt.AccessKeyId))
                    opt.AccessKeyId = resolvedConfig?["R2_ACCESS_KEY_ID"] ?? string.Empty;
                if (string.IsNullOrWhiteSpace(opt.SecretAccessKey))
                    opt.SecretAccessKey = resolvedConfig?["R2_SECRET_ACCESS_KEY"] ?? string.Empty;
                if (string.IsNullOrWhiteSpace(opt.PublicBaseUrl))
                    opt.PublicBaseUrl = resolvedConfig?["R2_PUBLIC_BASE_URL"] ?? string.Empty;
                if (string.IsNullOrWhiteSpace(opt.Region))
                    opt.Region = resolvedConfig?["R2_REGION"] ?? "auto";
            });

        services.AddSingleton<IBannerStoragePolicy, BannerStoragePolicy>();
        services.AddScoped<LocalFileStorageService>();
        services.AddHttpClient<S3CompatibleFileStorageService>(client =>
        {
            client.Timeout = TimeSpan.FromSeconds(30);
            client.DefaultRequestHeaders.Add("User-Agent", "TournamentCreator/1.0");
        });
        services.AddScoped<IFileStorageService>(sp =>
        {
            var storageOptions = sp.GetRequiredService<IOptions<FileStorageOptions>>().Value;
            return storageOptions.IsR2Configured
                ? sp.GetRequiredService<S3CompatibleFileStorageService>()
                : sp.GetRequiredService<LocalFileStorageService>();
        });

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
