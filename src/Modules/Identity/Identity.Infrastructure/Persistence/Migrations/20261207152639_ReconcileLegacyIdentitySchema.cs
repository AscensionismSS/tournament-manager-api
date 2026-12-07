using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Identity.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ReconcileLegacyIdentitySchema : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                ALTER TABLE "users" ADD COLUMN IF NOT EXISTS "SteamId" numeric(20,0);
                ALTER TABLE "users" ADD COLUMN IF NOT EXISTS "IsSteamLocked" boolean NOT NULL DEFAULT FALSE;
                ALTER TABLE "users" ADD COLUMN IF NOT EXISTS "DotaRankTier" integer;
                ALTER TABLE "users" ADD COLUMN IF NOT EXISTS "DotaLeaderboardRank" integer;
                ALTER TABLE "users" ADD COLUMN IF NOT EXISTS "DotaPersonaName" character varying(128);
                ALTER TABLE "users" ADD COLUMN IF NOT EXISTS "DotaAvatarUrl" character varying(512);
                ALTER TABLE "users" ADD COLUMN IF NOT EXISTS "LastDotaSyncAtUtc" timestamp with time zone;
                ALTER TABLE "users" ADD COLUMN IF NOT EXISTS "TwitchLogin" character varying(25);
                ALTER TABLE "users" ADD COLUMN IF NOT EXISTS "ShowInTsurusLive" boolean NOT NULL DEFAULT TRUE;
                ALTER TABLE "users" ADD COLUMN IF NOT EXISTS "TwitchLastLiveAtUtc" timestamp with time zone;
                ALTER TABLE "users" ADD COLUMN IF NOT EXISTS "Roles" character varying(256) NOT NULL DEFAULT '';
                ALTER TABLE "users" ADD COLUMN IF NOT EXISTS "PreferredRole" character varying(50);
                ALTER TABLE "users" ADD COLUMN IF NOT EXISTS "IsActive" boolean NOT NULL DEFAULT TRUE;
                ALTER TABLE "users" ADD COLUMN IF NOT EXISTS "IsTournamentEligible" boolean NOT NULL DEFAULT TRUE;
                ALTER TABLE "users" ADD COLUMN IF NOT EXISTS "StatusReason" character varying(500);
                ALTER TABLE "users" ADD COLUMN IF NOT EXISTS "CreatedAtUtc" timestamp with time zone NOT NULL DEFAULT NOW();
                ALTER TABLE "users" ADD COLUMN IF NOT EXISTS "LastLoginAtUtc" timestamp with time zone;
                ALTER TABLE "users" ADD COLUMN IF NOT EXISTS "PasswordChangedAtUtc" timestamp with time zone;
                ALTER TABLE "users" ADD COLUMN IF NOT EXISTS "PreferredLandingPage" character varying(50) NOT NULL DEFAULT 'Player';

                CREATE UNIQUE INDEX IF NOT EXISTS "IX_users_SteamId" ON "users" ("SteamId") WHERE "SteamId" IS NOT NULL;
                CREATE UNIQUE INDEX IF NOT EXISTS "IX_users_TwitchLogin" ON "users" ("TwitchLogin") WHERE "TwitchLogin" IS NOT NULL;

                CREATE TABLE IF NOT EXISTS "invitations" (
                    "Id" uuid NOT NULL,
                    "Code" character varying(64) NOT NULL,
                    "Email" character varying(256) NOT NULL,
                    "TargetRole" character varying(50) NOT NULL,
                    "CreatedByUserId" uuid NOT NULL,
                    "CreatedAtUtc" timestamp with time zone NOT NULL,
                    "ExpiresAtUtc" timestamp with time zone NOT NULL,
                    "UsedAtUtc" timestamp with time zone,
                    "UsedByUserId" uuid,
                    "IsRevoked" boolean NOT NULL DEFAULT FALSE,
                    "RevokedAtUtc" timestamp with time zone,
                    CONSTRAINT "PK_invitations" PRIMARY KEY ("Id")
                );
                ALTER TABLE "invitations" ADD COLUMN IF NOT EXISTS "UsedAtUtc" timestamp with time zone;
                ALTER TABLE "invitations" ADD COLUMN IF NOT EXISTS "UsedByUserId" uuid;
                ALTER TABLE "invitations" ADD COLUMN IF NOT EXISTS "IsRevoked" boolean NOT NULL DEFAULT FALSE;
                ALTER TABLE "invitations" ADD COLUMN IF NOT EXISTS "RevokedAtUtc" timestamp with time zone;
                CREATE UNIQUE INDEX IF NOT EXISTS "IX_invitations_Code" ON "invitations" ("Code");
                CREATE INDEX IF NOT EXISTS "IX_invitations_Email" ON "invitations" ("Email");

                CREATE TABLE IF NOT EXISTS "AccountRecoveryTokens" (
                    "Id" uuid NOT NULL,
                    "UserId" uuid NOT NULL,
                    "Email" character varying(256) NOT NULL,
                    "Token" character varying(512) NOT NULL,
                    "Type" integer NOT NULL,
                    "CreatedAtUtc" timestamp with time zone NOT NULL,
                    "ExpiresAtUtc" timestamp with time zone NOT NULL,
                    "IsUsed" boolean NOT NULL,
                    "UsedAtUtc" timestamp with time zone,
                    CONSTRAINT "PK_AccountRecoveryTokens" PRIMARY KEY ("Id")
                );
                ALTER TABLE "AccountRecoveryTokens" ALTER COLUMN "Token" TYPE character varying(512);
                CREATE UNIQUE INDEX IF NOT EXISTS "IX_AccountRecoveryTokens_Token" ON "AccountRecoveryTokens" ("Token");
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
