using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sgt.Modules.CasinoPlayer.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PlayerHistoryAndHost : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "host_id",
                schema: "casino_player",
                table: "players",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "player_history",
                schema: "casino_player",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    player_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    detail = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    actor = table.Column<Guid>(type: "uuid", nullable: false),
                    terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    correlation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_player_history", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_players_tenant_id_host_id",
                schema: "casino_player",
                table: "players",
                columns: new[] { "tenant_id", "host_id" });

            migrationBuilder.CreateIndex(
                name: "ix_player_history_tenant_id_player_id_occurred_at_id",
                schema: "casino_player",
                table: "player_history",
                columns: new[] { "tenant_id", "player_id", "occurred_at", "id" });

            // Değer/denetim kayıtları değişmez: UPDATE ve DELETE reddedilir.
            migrationBuilder.Sql(@"
CREATE OR REPLACE FUNCTION casino_player.reject_record_mutation() RETURNS trigger AS $$
BEGIN
    RAISE EXCEPTION '% tablosu yalnızca eklenir; % yapılamaz.', TG_TABLE_NAME, TG_OP USING ERRCODE = 'restrict_violation';
END;
$$ LANGUAGE plpgsql;
CREATE TRIGGER player_history_append_only BEFORE UPDATE OR DELETE ON casino_player.player_history
FOR EACH ROW EXECUTE FUNCTION casino_player.reject_record_mutation();");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS player_history_append_only ON casino_player.player_history;");
            migrationBuilder.DropTable(
                name: "player_history",
                schema: "casino_player");

            migrationBuilder.DropIndex(
                name: "ix_players_tenant_id_host_id",
                schema: "casino_player",
                table: "players");

            migrationBuilder.DropColumn(
                name: "host_id",
                schema: "casino_player",
                table: "players");
        }
    }
}
