using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tournaments.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialTournaments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "DraftSessions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TournamentId = table.Column<Guid>(type: "uuid", nullable: false),
                    State = table.Column<string>(type: "text", nullable: false),
                    TargetTeamCount = table.Column<int>(type: "integer", nullable: false),
                    CurrentPickIndex = table.Column<int>(type: "integer", nullable: false),
                    DraftVersion = table.Column<int>(type: "integer", nullable: false),
                    SubstitutingPlayerId = table.Column<Guid>(type: "uuid", nullable: true),
                    SubstitutingTeamId = table.Column<Guid>(type: "uuid", nullable: true),
                    PreviousState = table.Column<string>(type: "text", nullable: true),
                    PlayerPool = table.Column<string>(type: "jsonb", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DraftSessions", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "MatchSeries",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TournamentId = table.Column<Guid>(type: "uuid", nullable: false),
                    SlotCode = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    Round = table.Column<int>(type: "integer", nullable: false, defaultValue: 1),
                    Format = table.Column<string>(type: "text", nullable: false),
                    Status = table.Column<string>(type: "text", nullable: false),
                    TeamAId = table.Column<Guid>(type: "uuid", nullable: true),
                    TeamAName = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    ScoreTeamA = table.Column<int>(type: "integer", nullable: false),
                    TeamBId = table.Column<Guid>(type: "uuid", nullable: true),
                    TeamBName = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    ScoreTeamB = table.Column<int>(type: "integer", nullable: false),
                    WinnerTeamId = table.Column<Guid>(type: "uuid", nullable: true),
                    LoserTeamId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MatchSeries", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "SystemSecuritySettings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    LockResultSubmission = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    LockTournamentRegistration = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    LockTournamentCreation = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    LockDraftPicks = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    MaintenanceMode = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    Message = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    UpdatedBy = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SystemSecuritySettings", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Tournaments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    Status = table.Column<string>(type: "text", nullable: false),
                    DraftSessionId = table.Column<Guid>(type: "uuid", nullable: true),
                    BannerUrl = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    ChampionId = table.Column<Guid>(type: "uuid", nullable: true),
                    ChampionName = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    IsResultSubmissionLocked = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    ResultLockReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    ResultLockedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ResultLockedBy = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LastUpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    GroupCount = table.Column<int>(type: "integer", nullable: false),
                    FormatPlayoff = table.Column<string>(type: "text", nullable: false),
                    TeamCount = table.Column<int>(type: "integer", nullable: false),
                    FormatType = table.Column<string>(type: "text", nullable: false),
                    GrandFinalSeriesFormat = table.Column<string>(type: "text", nullable: false),
                    GroupStageFormat = table.Column<string>(type: "text", nullable: true),
                    PlayoffSeriesFormat = table.Column<string>(type: "text", nullable: false),
                    BracketSlots = table.Column<string>(type: "jsonb", nullable: true),
                    Teams = table.Column<string>(type: "jsonb", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Tournaments", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "DraftTeams",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    CaptainId = table.Column<Guid>(type: "uuid", nullable: true),
                    PickOrder = table.Column<int>(type: "integer", nullable: false),
                    DraftSessionId = table.Column<Guid>(type: "uuid", nullable: true),
                    Reserves = table.Column<string>(type: "jsonb", nullable: true),
                    Starters = table.Column<string>(type: "jsonb", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DraftTeams", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DraftTeams_DraftSessions_DraftSessionId",
                        column: x => x.DraftSessionId,
                        principalTable: "DraftSessions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "MatchGames",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    MatchSeriesId = table.Column<Guid>(type: "uuid", nullable: false),
                    GameNumber = table.Column<int>(type: "integer", nullable: false),
                    ResultSource = table.Column<string>(type: "text", nullable: false),
                    WinnerTeamId = table.Column<Guid>(type: "uuid", nullable: false),
                    DurationSeconds = table.Column<long>(type: "bigint", nullable: false),
                    TeamAKills = table.Column<int>(type: "integer", nullable: false),
                    TeamBKills = table.Column<int>(type: "integer", nullable: false),
                    IsWalkover = table.Column<bool>(type: "boolean", nullable: false),
                    DotaMatchId = table.Column<long>(type: "bigint", nullable: true),
                    FirstPickTeamId = table.Column<Guid>(type: "uuid", nullable: true),
                    TeamABanHeroIds = table.Column<string>(type: "jsonb", nullable: false),
                    TeamBBanHeroIds = table.Column<string>(type: "jsonb", nullable: false),
                    TeamARoshanKills = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    TeamBRoshanKills = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    TeamAAegisStolen = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    TeamBAegisStolen = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    PlayerStats = table.Column<string>(type: "jsonb", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MatchGames", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MatchGames_MatchSeries_MatchSeriesId",
                        column: x => x.MatchSeriesId,
                        principalTable: "MatchSeries",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DraftSessions_TournamentId",
                table: "DraftSessions",
                column: "TournamentId");

            migrationBuilder.CreateIndex(
                name: "IX_DraftTeams_DraftSessionId",
                table: "DraftTeams",
                column: "DraftSessionId");

            migrationBuilder.CreateIndex(
                name: "IX_MatchGames_MatchSeriesId",
                table: "MatchGames",
                column: "MatchSeriesId");

            migrationBuilder.CreateIndex(
                name: "IX_MatchGames_MatchSeriesId_GameNumber",
                table: "MatchGames",
                columns: new[] { "MatchSeriesId", "GameNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MatchSeries_TournamentId",
                table: "MatchSeries",
                column: "TournamentId");

            migrationBuilder.CreateIndex(
                name: "IX_MatchSeries_TournamentId_SlotCode",
                table: "MatchSeries",
                columns: new[] { "TournamentId", "SlotCode" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DraftTeams");

            migrationBuilder.DropTable(
                name: "MatchGames");

            migrationBuilder.DropTable(
                name: "SystemSecuritySettings");

            migrationBuilder.DropTable(
                name: "Tournaments");

            migrationBuilder.DropTable(
                name: "DraftSessions");

            migrationBuilder.DropTable(
                name: "MatchSeries");
        }
    }
}
