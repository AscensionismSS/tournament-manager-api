using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tournaments.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ReconcileLegacyTournamentsSchema : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                ALTER TABLE "Tournaments" ADD COLUMN IF NOT EXISTS "BannerUrl" character varying(500);
                ALTER TABLE "Tournaments" ADD COLUMN IF NOT EXISTS "ChampionId" uuid;
                ALTER TABLE "Tournaments" ADD COLUMN IF NOT EXISTS "ChampionName" character varying(150);
                ALTER TABLE "Tournaments" ADD COLUMN IF NOT EXISTS "IsResultSubmissionLocked" boolean NOT NULL DEFAULT FALSE;
                ALTER TABLE "Tournaments" ADD COLUMN IF NOT EXISTS "ResultLockReason" character varying(500);
                ALTER TABLE "Tournaments" ADD COLUMN IF NOT EXISTS "ResultLockedAtUtc" timestamp with time zone;
                ALTER TABLE "Tournaments" ADD COLUMN IF NOT EXISTS "ResultLockedBy" character varying(150);

                ALTER TABLE "MatchSeries" ADD COLUMN IF NOT EXISTS "Round" integer NOT NULL DEFAULT 1;

                ALTER TABLE "MatchGames" ADD COLUMN IF NOT EXISTS "FirstPickTeamId" uuid;
                ALTER TABLE "MatchGames" ADD COLUMN IF NOT EXISTS "TeamABanHeroIds" jsonb NOT NULL DEFAULT '[]'::jsonb;
                ALTER TABLE "MatchGames" ADD COLUMN IF NOT EXISTS "TeamBBanHeroIds" jsonb NOT NULL DEFAULT '[]'::jsonb;
                ALTER TABLE "MatchGames" ADD COLUMN IF NOT EXISTS "TeamARoshanKills" integer NOT NULL DEFAULT 0;
                ALTER TABLE "MatchGames" ADD COLUMN IF NOT EXISTS "TeamBRoshanKills" integer NOT NULL DEFAULT 0;
                ALTER TABLE "MatchGames" ADD COLUMN IF NOT EXISTS "TeamAAegisStolen" integer NOT NULL DEFAULT 0;
                ALTER TABLE "MatchGames" ADD COLUMN IF NOT EXISTS "TeamBAegisStolen" integer NOT NULL DEFAULT 0;

                ALTER TABLE "DraftSessions" ADD COLUMN IF NOT EXISTS "PreviousState" text;

                CREATE TABLE IF NOT EXISTS "SystemSecuritySettings" (
                    "Id" uuid NOT NULL,
                    "LockResultSubmission" boolean NOT NULL DEFAULT FALSE,
                    "LockTournamentRegistration" boolean NOT NULL DEFAULT FALSE,
                    "LockTournamentCreation" boolean NOT NULL DEFAULT FALSE,
                    "LockDraftPicks" boolean NOT NULL DEFAULT FALSE,
                    "MaintenanceMode" boolean NOT NULL DEFAULT FALSE,
                    "Message" character varying(1000),
                    "UpdatedAtUtc" timestamp with time zone,
                    "UpdatedBy" character varying(150),
                    CONSTRAINT "PK_SystemSecuritySettings" PRIMARY KEY ("Id")
                );
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
