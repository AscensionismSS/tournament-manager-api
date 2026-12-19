using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tournaments.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddTournamentPlayerAwards : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "TournamentPlayerAwards",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TournamentId = table.Column<Guid>(type: "uuid", nullable: false),
                    TournamentName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    TournamentBannerUrl = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    TeamId = table.Column<Guid>(type: "uuid", nullable: false),
                    TeamName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    DraftPlayerId = table.Column<Guid>(type: "uuid", nullable: false),
                    ExternalUserId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    PlayerName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    AwardCode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Category = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Title = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    Description = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false),
                    Value = table.Column<double>(type: "double precision", nullable: false),
                    DisplayValue = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    HeroId = table.Column<int>(type: "integer", nullable: false),
                    HeroName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    MatchSeriesId = table.Column<Guid>(type: "uuid", nullable: false),
                    GameNumber = table.Column<int>(type: "integer", nullable: false),
                    AwardedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TournamentPlayerAwards", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_TournamentPlayerAwards_DraftPlayerId",
                table: "TournamentPlayerAwards",
                column: "DraftPlayerId");

            migrationBuilder.CreateIndex(
                name: "IX_TournamentPlayerAwards_ExternalUserId",
                table: "TournamentPlayerAwards",
                column: "ExternalUserId");

            migrationBuilder.CreateIndex(
                name: "IX_TournamentPlayerAwards_TournamentId",
                table: "TournamentPlayerAwards",
                column: "TournamentId");

            migrationBuilder.CreateIndex(
                name: "IX_TournamentPlayerAwards_TournamentId_AwardCode",
                table: "TournamentPlayerAwards",
                columns: new[] { "TournamentId", "AwardCode" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TournamentPlayerAwards");
        }
    }
}
