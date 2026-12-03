using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sgt.Modules.CasinoPlayer.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PlayerDocuments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "player_documents",
                schema: "casino_player",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    player_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    file_name_cipher = table.Column<string>(type: "text", nullable: false),
                    content_type = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    size_bytes = table.Column<long>(type: "bigint", nullable: false),
                    sha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    storage_key = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    uploaded_by = table.Column<Guid>(type: "uuid", nullable: false),
                    uploaded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    archived_by = table.Column<Guid>(type: "uuid", nullable: true),
                    archived_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_player_documents", x => x.id);
                    table.CheckConstraint("ck_player_documents_size_bytes", "size_bytes > 0");
                    table.CheckConstraint("ck_player_documents_kind", "kind IN ('Identity', 'ProofOfAddress', 'SourceOfFunds', 'Other')");
                    table.CheckConstraint("ck_player_documents_sha256", "sha256 ~ '^[0-9a-f]{64}$'");
                    table.ForeignKey(
                        name: "fk_player_documents_players_player_id",
                        column: x => x.player_id,
                        principalSchema: "casino_player",
                        principalTable: "players",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_player_documents_player_id_tenant_id",
                schema: "casino_player",
                table: "player_documents",
                columns: new[] { "player_id", "tenant_id" });

            migrationBuilder.CreateIndex(
                name: "ix_player_documents_storage_key",
                schema: "casino_player",
                table: "player_documents",
                column: "storage_key",
                unique: true);
            // Belge kaydı silinmez; yalnızca arşiv alanları (bir kez) doldurulabilir (Spec 021 KK7).
            migrationBuilder.Sql(@"
CREATE FUNCTION casino_player.guard_player_documents() RETURNS trigger AS $$
BEGIN
    IF TG_OP = 'DELETE' THEN
        RAISE EXCEPTION 'player_documents silinemez.' USING ERRCODE = 'restrict_violation';
    END IF;
    IF OLD.archived_at IS NOT NULL
       OR (to_jsonb(NEW) - 'archived_by' - 'archived_at') IS DISTINCT FROM (to_jsonb(OLD) - 'archived_by' - 'archived_at') THEN
        RAISE EXCEPTION 'player_documents yalnızca arşivlenebilir; başka değişiklik yapılamaz.' USING ERRCODE = 'restrict_violation';
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;
CREATE TRIGGER player_documents_guard BEFORE UPDATE OR DELETE ON casino_player.player_documents
FOR EACH ROW EXECUTE FUNCTION casino_player.guard_player_documents();");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS player_documents_guard ON casino_player.player_documents; DROP FUNCTION IF EXISTS casino_player.guard_player_documents();");
            migrationBuilder.DropTable(
                name: "player_documents",
                schema: "casino_player");
        }
    }
}
