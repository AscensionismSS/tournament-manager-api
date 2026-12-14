using Asp.Versioning;
using Identity.Application;
using Identity.Application.Common.Interfaces;
using Identity.Infrastructure;
using Identity.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Tournaments.Application;
using Tournaments.Application.Common.Interfaces;
using Tournaments.Infrastructure;
using TournamentCreator.WebApi.Hubs.v1;
using TournamentCreator.WebApi.Middlewares;
using TournamentCreator.WebApi.Services;

var builder = WebApplication.CreateBuilder(args);

// 1. Suporte Nativo a RFC 9457 (ProblemDetails) & IExceptionHandler
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

// 2. Versionamento Oficial de API por Rota (Asp.Versioning)
builder.Services.AddApiVersioning(options =>
{
    options.DefaultApiVersion = new ApiVersion(1, 0);
    options.AssumeDefaultVersionWhenUnspecified = true;
    options.ReportApiVersions = true; // Envia o header "api-supported-versions"
    options.ApiVersionReader = new UrlSegmentApiVersionReader();
}).AddApiExplorer(options =>
{
    options.GroupNameFormat = "'v'VVV";
    options.SubstituteApiVersionInUrl = true;
});

// Suporte a Documentação Interativa via Swagger/OpenAPI com JWT
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new Microsoft.OpenApi.OpenApiInfo
    {
        Title = "Tournament Creator API",
        Version = "v1",
        Description = "API oficial do motor de torneios e drafts em tempo real."
    });

    options.ResolveConflictingActions(apiDescriptions => apiDescriptions.First());

    options.AddSecurityDefinition("Bearer", new Microsoft.OpenApi.OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = Microsoft.OpenApi.SecuritySchemeType.Http,
        Scheme = "Bearer",
        BearerFormat = "JWT",
        In = Microsoft.OpenApi.ParameterLocation.Header,
        Description = "Insira o token JWT gerado pelo endpoint de login. Exemplo: eyJhbGciOi..."
    });

    options.AddSecurityRequirement(doc => new Microsoft.OpenApi.OpenApiSecurityRequirement
    {
        {
            new Microsoft.OpenApi.OpenApiSecuritySchemeReference("Bearer"),
            new List<string>()
        }
    });
});

// 3. Controllers, SignalR, SSE Webhook Stream e CORS
builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowReadingFromString;
    });
builder.Services.AddSignalR(options =>
{
    options.MaximumReceiveMessageSize = 32 * 1024; // 32 KB (proteção contra DoS por payload)
    options.EnableDetailedErrors = builder.Environment.IsDevelopment();
});
builder.Services.AddSingleton<SignalRUserConnectionRegistry>();
builder.Services.AddSingleton<TournamentWebhookStreamService>();
builder.Services.AddSingleton<IBannerImageValidator, BannerImageValidator>();
builder.Services.AddSingleton<IBannerImageOptimizer, WebpBannerImageOptimizer>();
builder.Services.AddScoped<ITournamentRealtimeNotifier, TournamentRealtimeNotifier>();
builder.Services.AddScoped<IUserRealtimeNotifier, UserRealtimeNotifier>();

// Política de CORS com suporte a origens configuráveis para produção e suporte a WebSockets/SignalR
builder.Services.AddCors();
builder.Services.AddOptions<Microsoft.AspNetCore.Cors.Infrastructure.CorsOptions>()
    .Configure<IConfiguration, IHostEnvironment>((corsOptions, config, env) =>
    {
        corsOptions.AddPolicy("AllowFrontend", policy =>
        {
            ProductionSecurityValidator.ConfigureCorsPolicy(
                policy,
                config["Cors:AllowedOrigins"],
                env.IsDevelopment());
        });
    });

// 4. Rate Limiting por IP para Endpoints Sensíveis (Autenticação, Recuperação, Convites e Steam/OpenDota)
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.OnRejected = async (context, cancellationToken) =>
    {
        context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        context.HttpContext.Response.ContentType = "application/problem+json";

        if (context.Lease.TryGetMetadata(System.Threading.RateLimiting.MetadataName.RetryAfter, out var retryAfter))
        {
            context.HttpContext.Response.Headers.RetryAfter = ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString();
        }

        var problem = new Microsoft.AspNetCore.Mvc.ProblemDetails
        {
            Status = StatusCodes.Status429TooManyRequests,
            Title = "Muitas Requisições",
            Type = "https://tournaments.local/errors/rate-limit-exceeded",
            Detail = "Limite de tentativas excedido para este endereço IP. Aguarde um minuto antes de tentar novamente.",
            Instance = context.HttpContext.Request.Path
        };

        await context.HttpContext.Response.WriteAsJsonAsync(
            problem,
            options: null,
            contentType: "application/problem+json",
            cancellationToken: cancellationToken);
    };

    static Func<HttpContext, System.Threading.RateLimiting.RateLimitPartition<string>> CreateIpFixedWindowPolicy(int permitLimit) =>
        httpContext => System.Threading.RateLimiting.RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: RateLimitClientIpResolver.ResolveClientIp(httpContext),
            factory: _ => new System.Threading.RateLimiting.FixedWindowRateLimiterOptions
            {
                PermitLimit = permitLimit,
                Window = TimeSpan.FromMinutes(1),
                QueueProcessingOrder = System.Threading.RateLimiting.QueueProcessingOrder.OldestFirst,
                QueueLimit = 0,
                AutoReplenishment = true
            });

    options.AddPolicy(ProductionSecurityValidator.RateLimitPolicyAuthStrict, CreateIpFixedWindowPolicy(10));
    options.AddPolicy(ProductionSecurityValidator.RateLimitPolicyAuthRefresh, CreateIpFixedWindowPolicy(30));
    options.AddPolicy(ProductionSecurityValidator.RateLimitPolicySteamPreview, CreateIpFixedWindowPolicy(20));
    options.AddPolicy(ProductionSecurityValidator.RateLimitPolicyUploadStrict, CreateIpFixedWindowPolicy(10));
});

// Normaliza URIs postgres:// / postgresql:// (ex: Neon/Render) para formato key=value do Npgsql antes do registro dos DbContexts
var configuredConnectionString = builder.Configuration.GetConnectionString("TournamentsDatabase");
var normalizedConnectionString = ProductionSecurityValidator.NormalizePostgresConnectionString(configuredConnectionString);
if (!string.Equals(configuredConnectionString, normalizedConnectionString, StringComparison.Ordinal))
{
    builder.Configuration["ConnectionStrings:TournamentsDatabase"] = normalizedConnectionString;
}

// 5. Módulos do Sistema (Modular Monolith)
builder.Services.AddTournamentsApplication();
builder.Services.AddTournamentsInfrastructure(builder.Configuration);
builder.Services.AddIdentityApplication();
builder.Services.AddIdentityInfrastructure(builder.Configuration);

var app = builder.Build();

// Validação Fail-Fast de Segredos em Produção (após Build para honrar todas as fontes de configuração, antes de abrir portas ou tocar no banco)
ProductionSecurityValidator.ValidateJwtSecret(
    app.Configuration["Jwt:SecretKey"],
    app.Environment.IsDevelopment());
ProductionSecurityValidator.ValidateDatabaseConnectionString(
    app.Configuration.GetConnectionString("TournamentsDatabase"),
    app.Environment.IsDevelopment());

// 5. Inicialização automática do banco de dados (habilitada por padrão em Dev e Produção, controlável via Database:InitializeOnStartup)
var initializeDbOnStartup = app.Configuration.GetValue<bool>("Database:InitializeOnStartup", true);
if (initializeDbOnStartup)
{
    using var scope = app.Services.CreateScope();
    var dbContext = scope.ServiceProvider.GetRequiredService<Tournaments.Infrastructure.Persistence.TournamentDbContext>();
    var identityDbContext = scope.ServiceProvider.GetRequiredService<Identity.Infrastructure.Persistence.IdentityDbContext>();
    var passwordHasher = scope.ServiceProvider.GetRequiredService<Identity.Application.Common.Interfaces.IPasswordHasher>();

    try
    {
        DatabaseMigrationBootstrapper.ApplyMigrationsAndSeedDefaults(dbContext, identityDbContext, app.Logger);

        var configuredAdminEmail = app.Configuration["AdminSeed:Email"];
        var adminEmail = string.IsNullOrWhiteSpace(configuredAdminEmail)
            ? RootOwnerOptions.DefaultEmail
            : configuredAdminEmail.Trim().ToLowerInvariant();

        // Seed Master SuperAdmin se a tabela estiver vazia; caso contrário, garante a integridade do proprietário raiz
        if (!identityDbContext.Users.Any())
        {
            var configuredAdminPassword = app.Configuration["AdminSeed:Password"];
            ProductionSecurityValidator.ValidateAdminSeedPassword(configuredAdminPassword, app.Environment.IsDevelopment());

            var adminPassword = string.IsNullOrWhiteSpace(configuredAdminPassword)
                ? "Admin123!"
                : configuredAdminPassword.Trim();

            var defaultAdmin = new Identity.Domain.Entities.User(
                adminEmail,
                passwordHasher.HashPassword(adminPassword),
                "Master Admin",
                Identity.Domain.Enums.UserRole.SuperAdmin
            );
            identityDbContext.Users.Add(defaultAdmin);
            identityDbContext.SaveChanges();
            app.Logger.LogInformation("SuperAdmin padrão criado com sucesso: {Email}", Identity.Application.Common.Security.EmailMasker.Mask(adminEmail));
        }
        else
        {
            var rootOwnerUser = identityDbContext.Users
                .FirstOrDefault(u => u.Email.ToLower() == adminEmail);

            if (rootOwnerUser is not null && rootOwnerUser.EnsureRootOwnerIntegrity())
            {
                identityDbContext.SaveChanges();
                app.Logger.LogWarning("Integridade do proprietário raiz ({Email}) restaurada automaticamente para Ativo e SuperAdmin.", Identity.Application.Common.Security.EmailMasker.Mask(adminEmail));
            }
        }
    }
    catch (InvalidOperationException)
    {
        throw;
    }
    catch (Exception ex)
    {
        app.Logger.LogWarning("PostgreSQL não conectado durante startup. As tabelas serão gerenciadas externamente ou quando o banco subir: {Message}", ex.Message);
    }
}

// 6. Pipeline de Tratamento Global de Exceções, Headers de Segurança e Middlewares
var forwardedHeadersOptions = new ForwardedHeadersOptions
{
    ForwardedHeaders = Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedFor
                     | Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedProto,
    ForwardLimit = 2
};
forwardedHeadersOptions.KnownIPNetworks.Clear();
forwardedHeadersOptions.KnownProxies.Clear();
forwardedHeadersOptions.KnownIPNetworks.Add(System.Net.IPNetwork.Parse("127.0.0.0/8"));
forwardedHeadersOptions.KnownIPNetworks.Add(System.Net.IPNetwork.Parse("10.0.0.0/8"));
forwardedHeadersOptions.KnownIPNetworks.Add(System.Net.IPNetwork.Parse("172.16.0.0/12"));
forwardedHeadersOptions.KnownIPNetworks.Add(System.Net.IPNetwork.Parse("192.168.0.0/16"));
forwardedHeadersOptions.KnownIPNetworks.Add(System.Net.IPNetwork.Parse("100.64.0.0/10"));
forwardedHeadersOptions.KnownIPNetworks.Add(System.Net.IPNetwork.Parse("::1/128"));
forwardedHeadersOptions.KnownIPNetworks.Add(System.Net.IPNetwork.Parse("fc00::/7"));
app.UseForwardedHeaders(forwardedHeadersOptions);

app.Use(async (context, next) =>
{
    context.Response.OnStarting(static state =>
    {
        var httpContext = (HttpContext)state;
        httpContext.Response.Headers.TryAdd("X-Content-Type-Options", "nosniff");
        httpContext.Response.Headers.TryAdd("X-Frame-Options", "DENY");
        httpContext.Response.Headers.TryAdd("Referrer-Policy", "strict-origin-when-cross-origin");
        httpContext.Response.Headers.TryAdd("Permissions-Policy", "camera=(), microphone=(), geolocation=()");
        if (!httpContext.Request.Path.StartsWithSegments("/swagger", StringComparison.OrdinalIgnoreCase))
        {
            httpContext.Response.Headers.TryAdd("Content-Security-Policy", "default-src 'none'; frame-ancestors 'none'");
        }
        if (httpContext.Request.Path.StartsWithSegments("/api/v1/auth", StringComparison.OrdinalIgnoreCase))
        {
            httpContext.Response.Headers["Cache-Control"] = "no-store, no-cache, must-revalidate";
            httpContext.Response.Headers["Pragma"] = "no-cache";
        }
        return Task.CompletedTask;
    }, context);

    await next();
});

app.UseExceptionHandler();

app.UseCors("AllowFrontend");
app.UseStaticFiles();

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
    app.UseHttpsRedirection();
}

app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

var enableSwagger = app.Environment.IsDevelopment() || app.Configuration.GetValue<bool>("Swagger:Enabled", false);
if (enableSwagger)
{
    app.UseSwagger();
    app.UseSwaggerUI(c =>
    {
        c.SwaggerEndpoint("/swagger/v1/swagger.json", "Tournament Creator API v1");
        c.RoutePrefix = "swagger";
    });
}

app.MapControllers();

// Health Check público e para orquestradores (Kubernetes / Docker)
app.MapMethods("/healthz", ["GET", "HEAD"], () => Results.Ok("OK")).AllowAnonymous();
app.MapMethods("/api/v1/health", ["GET", "HEAD"], () => Results.Ok(new 
{ 
    status = "Healthy", 
    timestampUtc = DateTime.UtcNow 
})).AllowAnonymous();

// 7. Hub SignalR versionado
app.MapHub<TournamentDraftHub>("/hubs/v1/tournament-draft");

app.Run();

// Necessário para que WebApplicationFactory<Program> nos testes de integração possa referenciar a classe Program
public partial class Program { }
