using System.Data;
using Identity.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Tournaments.Domain.Entities;
using Tournaments.Infrastructure.Persistence;

namespace TournamentCreator.WebApi.Services;

public static class DatabaseMigrationBootstrapper
{
    public static void ApplyMigrationsAndSeedDefaults(
        TournamentDbContext tournamentDbContext,
        IdentityDbContext identityDbContext,
        ILogger logger)
    {
        BaselineIfLegacyEnsureCreated(
            tournamentDbContext,
            historyTable: "__EFMigrationsHistory_Tournaments",
            primaryTable: "Tournaments",
            logger: logger);
        tournamentDbContext.Database.Migrate();

        BaselineIfLegacyEnsureCreated(
            identityDbContext,
            historyTable: "__EFMigrationsHistory_Identity",
            primaryTable: "users",
            logger: logger);
        identityDbContext.Database.Migrate();

        if (!tournamentDbContext.SystemSecuritySettings.Any())
        {
            tournamentDbContext.SystemSecuritySettings.Add(SystemSecuritySettings.CreateDefault());
            tournamentDbContext.SaveChanges();
        }
    }

    private static void BaselineIfLegacyEnsureCreated(
        DbContext dbContext,
        string historyTable,
        string primaryTable,
        ILogger logger)
    {
        var initialMigrationId = dbContext.Database.GetMigrations().FirstOrDefault();
        if (string.IsNullOrWhiteSpace(initialMigrationId))
        {
            return;
        }

        var conn = dbContext.Database.GetDbConnection();
        var shouldClose = conn.State != ConnectionState.Open;
        if (shouldClose)
        {
            conn.Open();
        }

        try
        {
            using var checkCmd = conn.CreateCommand();
            checkCmd.CommandText = $"""
                SELECT to_regclass('public."{historyTable}"') IS NULL
                   AND to_regclass('public."{primaryTable}"') IS NOT NULL;
                """;
            var needsBaseline = checkCmd.ExecuteScalar() is true;
            if (!needsBaseline)
            {
                return;
            }

            using var createCmd = conn.CreateCommand();
            createCmd.CommandText = $"""
                CREATE TABLE IF NOT EXISTS "{historyTable}" (
                    "MigrationId" character varying(150) NOT NULL,
                    "ProductVersion" character varying(32) NOT NULL,
                    CONSTRAINT "PK_{historyTable}" PRIMARY KEY ("MigrationId")
                );
                """;
            createCmd.ExecuteNonQuery();

            var productVersion = typeof(DbContext).Assembly.GetName().Version?.ToString(3) ?? "10.0.0";
            using var insertCmd = conn.CreateCommand();
            insertCmd.CommandText = $"""
                INSERT INTO "{historyTable}" ("MigrationId", "ProductVersion")
                VALUES (@migrationId, @productVersion)
                ON CONFLICT ("MigrationId") DO NOTHING;
                """;

            var p1 = insertCmd.CreateParameter();
            p1.ParameterName = "@migrationId";
            p1.Value = initialMigrationId;
            insertCmd.Parameters.Add(p1);

            var p2 = insertCmd.CreateParameter();
            p2.ParameterName = "@productVersion";
            p2.Value = productVersion;
            insertCmd.Parameters.Add(p2);

            insertCmd.ExecuteNonQuery();
            logger.LogInformation(
                "Banco legado detectado para {DbContext}; histórico '{HistoryTable}' inicializado com '{MigrationId}'.",
                dbContext.GetType().Name,
                historyTable,
                initialMigrationId);
        }
        finally
        {
            if (shouldClose && conn.State == ConnectionState.Open)
            {
                conn.Close();
            }
        }
    }
}
