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

            // Serbest metin notu şifreli saklanır (ADR-0005); uygulama yazar, SQL şifreleyemez.
            migrationBuilder.AddColumn<string>(
                name: "pref_notes_cipher",
                schema: "casino_player",
                table: "players",
                type: "text",
                nullable: true);

            // Doğum günü sorgusu için yılsız ay/gün; mevcut oyuncular birth_date'ten doldurulur.
            migrationBuilder.AddColumn<short>(
                name: "birth_month",
                schema: "casino_player",
                table: "players",
                type: "smallint",
                nullable: false,
                defaultValue: (short)1);

            migrationBuilder.AddColumn<short>(
                name: "birth_day",
                schema: "casino_player",
                table: "players",
                type: "smallint",
                nullable: false,
                defaultValue: (short)1);

            migrationBuilder.Sql(@"UPDATE casino_player.players SET birth_month = EXTRACT(MONTH FROM birth_date)::smallint, birth_day = EXTRACT(DAY FROM birth_date)::smallint;");
            migrationBuilder.Sql(@"ALTER TABLE casino_player.players ALTER COLUMN birth_month DROP DEFAULT, ALTER COLUMN birth_day DROP DEFAULT;");

            migrationBuilder.AddCheckConstraint(
                name: "ck_players_birth_month",
                schema: "casino_player",
                table: "players",
                sql: "birth_month BETWEEN 1 AND 12");

            migrationBuilder.AddCheckConstraint(
                name: "ck_players_birth_day",
                schema: "casino_player",
                table: "players",
                sql: "birth_day BETWEEN 1 AND 31");

            migrationBuilder.CreateIndex(
                name: "ix_players_tenant_id_birth_month_birth_day",
                schema: "casino_player",
                table: "players",
                columns: new[] { "tenant_id", "birth_month", "birth_day" });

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

            // Not: pref_notes_cipher düşer; kayıt önceki sürümde de bu kolon olmadığından veri kaybı kasıtlıdır
            // (şifreli notu düz metne geri çevirmek güvenlik gerilemesi olurdu). Geri dönüş öncesi gerekirse dışa aktarın.
            migrationBuilder.DropIndex(
                name: "ix_players_tenant_id_birth_month_birth_day",
                schema: "casino_player",
                table: "players");

            migrationBuilder.DropCheckConstraint(name: "ck_players_birth_month", schema: "casino_player", table: "players");
            migrationBuilder.DropCheckConstraint(name: "ck_players_birth_day", schema: "casino_player", table: "players");
            migrationBuilder.DropColumn(name: "birth_month", schema: "casino_player", table: "players");
            migrationBuilder.DropColumn(name: "birth_day", schema: "casino_player", table: "players");

            migrationBuilder.DropColumn(
                name: "pref_notes_cipher",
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
