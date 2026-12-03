using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sgt.Modules.CasinoPlayer.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PreferencesAndBirthdays : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "pref_dealer",
                schema: "casino_player",
                table: "players",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "pref_drink",
                schema: "casino_player",
                table: "players",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "pref_notes",
                schema: "casino_player",
                table: "players",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "pref_smoking",
                schema: "casino_player",
                table: "players",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "NoPreference");

            migrationBuilder.AddColumn<string>(
                name: "pref_table",
                schema: "casino_player",
                table: "players",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "birthday_notices",
                schema: "casino_player",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    player_id = table.Column<Guid>(type: "uuid", nullable: false),
                    year = table.Column<int>(type: "integer", nullable: false),
                    event_id = table.Column<Guid>(type: "uuid", nullable: false),
                    published_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_birthday_notices", x => new { x.tenant_id, x.player_id, x.year });
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "birthday_notices",
                schema: "casino_player");

            migrationBuilder.DropColumn(
                name: "pref_dealer",
                schema: "casino_player",
                table: "players");

            migrationBuilder.DropColumn(
                name: "pref_drink",
                schema: "casino_player",
                table: "players");

            migrationBuilder.DropColumn(
                name: "pref_notes",
                schema: "casino_player",
                table: "players");

            migrationBuilder.DropColumn(
                name: "pref_smoking",
                schema: "casino_player",
                table: "players");

            migrationBuilder.DropColumn(
                name: "pref_table",
                schema: "casino_player",
                table: "players");
        }
    }
}
