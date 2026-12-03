using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sgt.Modules.GamingFloor.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InspectorHands : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "opening_stock",
                schema: "gaming_floor",
                table: "table_sessions",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "chips_in_front",
                schema: "gaming_floor",
                table: "ratings",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<int>(
                name: "hand_count",
                schema: "gaming_floor",
                table: "ratings",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<decimal>(
                name: "hand_result",
                schema: "gaming_floor",
                table: "ratings",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "last_entry_at",
                schema: "gaming_floor",
                table: "ratings",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "opening_chips",
                schema: "gaming_floor",
                table: "ratings",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<int>(
                name: "seat",
                schema: "gaming_floor",
                table: "ratings",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "total_bet",
                schema: "gaming_floor",
                table: "ratings",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.CreateTable(
                name: "casino_terminals",
                schema: "gaming_floor",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    registered_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    revoked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_casino_terminals", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "chip_entries",
                schema: "gaming_floor",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    rating_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    bet = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    chip_delta = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    chips_after = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    total_bet_after = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    hand_number = table.Column<int>(type: "integer", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    correlation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    currency = table.Column<string>(type: "character(3)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_chip_entries", x => new { x.tenant_id, x.request_id });
                });

            migrationBuilder.CreateIndex(
                name: "ix_ratings_table_id_seat",
                schema: "gaming_floor",
                table: "ratings",
                columns: new[] { "table_id", "seat" },
                unique: true,
                filter: "finished_at IS NULL AND seat IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_casino_terminals_tenant_id_code",
                schema: "gaming_floor",
                table: "casino_terminals",
                columns: new[] { "tenant_id", "code" },
                unique: true);

            // Günlük/aralık okumaları (kiracı, zaman); tablo başına el sonucu toplamı (HandResultSince) için (kiracı, masa, başlangıç).
            migrationBuilder.CreateIndex(
                name: "ix_chip_entries_tenant_id_at",
                schema: "gaming_floor",
                table: "chip_entries",
                columns: new[] { "tenant_id", "at" });

            migrationBuilder.CreateIndex(
                name: "ix_ratings_tenant_id_table_id_started_at",
                schema: "gaming_floor",
                table: "ratings",
                columns: new[] { "tenant_id", "table_id", "started_at" });

            migrationBuilder.CreateIndex(
                name: "ix_chip_entries_rating_id",
                schema: "gaming_floor",
                table: "chip_entries",
                column: "rating_id");

            // Spec 027-029: bütünlük kuralları DB'de de uygulanır (uygulama kontrolüne ek).
            migrationBuilder.Sql(@"
ALTER TABLE gaming_floor.table_sessions ADD CONSTRAINT ck_table_sessions_opening_stock CHECK (opening_stock >= 0);
ALTER TABLE gaming_floor.ratings ADD CONSTRAINT ck_ratings_seat CHECK (seat IS NULL OR seat BETWEEN 1 AND 12);
ALTER TABLE gaming_floor.ratings ADD CONSTRAINT ck_ratings_chips CHECK (opening_chips >= 0 AND chips_in_front >= 0 AND total_bet >= 0 AND hand_count >= 0);
ALTER TABLE gaming_floor.casino_terminals ADD CONSTRAINT ck_casino_terminals_code
    CHECK (code = upper(btrim(code)) AND char_length(code) BETWEEN 2 AND 100 AND code NOT LIKE 'IP:%');
ALTER TABLE gaming_floor.casino_terminals ADD CONSTRAINT ck_casino_terminals_kind CHECK (kind IN ('Tablet', 'TablePc'));
ALTER TABLE gaming_floor.chip_entries ADD CONSTRAINT ck_chip_entries_currency CHECK (currency IN ('TRY','EUR','GBP','USD'));
ALTER TABLE gaming_floor.chip_entries ADD CONSTRAINT ck_chip_entries_kind CHECK (kind IN ('Hand', 'Adjustment'));
ALTER TABLE gaming_floor.chip_entries ADD CONSTRAINT ck_chip_entries_amounts
    CHECK (((kind = 'Hand' AND bet > 0) OR (kind = 'Adjustment' AND bet = 0 AND chip_delta <> 0)) AND chips_after >= 0 AND total_bet_after >= 0 AND hand_number >= 0);
ALTER TABLE gaming_floor.chip_entries ADD CONSTRAINT fk_chip_entries_ratings FOREIGN KEY (rating_id) REFERENCES gaming_floor.ratings (id);

CREATE FUNCTION gaming_floor.reject_chip_entry_mutation() RETURNS trigger AS $$
BEGIN
    RAISE EXCEPTION 'gaming_floor.chip_entries append-only: % yasak', TG_OP;
END;
$$ LANGUAGE plpgsql;

CREATE TRIGGER chip_entries_append_only BEFORE UPDATE OR DELETE ON gaming_floor.chip_entries
FOR EACH ROW EXECUTE FUNCTION gaming_floor.reject_chip_entry_mutation();

-- Giriş, kendi kiracısının rating'ine yazılır (satır kiracısı = rating kiracısı).
CREATE FUNCTION gaming_floor.check_chip_entry_tenant() RETURNS trigger AS $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM gaming_floor.ratings r WHERE r.id = NEW.rating_id AND r.tenant_id = NEW.tenant_id) THEN
        RAISE EXCEPTION 'gaming_floor.chip_entries: rating kiracısı eşleşmiyor';
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;

CREATE TRIGGER chip_entries_tenant BEFORE INSERT ON gaming_floor.chip_entries
FOR EACH ROW EXECUTE FUNCTION gaming_floor.check_chip_entry_tenant();");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Değer kaydı silinmez: chip girişi varsa geri alma anlamlı hatayla durur (append-only).
            migrationBuilder.Sql(@"
DO $$
BEGIN
    IF EXISTS (SELECT 1 FROM gaming_floor.chip_entries) THEN
        RAISE EXCEPTION 'InspectorHands geri alınamaz: chip_entries kayıt içeriyor (append-only değer kaydı).';
    END IF;
END $$;
DROP TRIGGER IF EXISTS chip_entries_tenant ON gaming_floor.chip_entries;
DROP TRIGGER IF EXISTS chip_entries_append_only ON gaming_floor.chip_entries;");

            migrationBuilder.DropTable(
                name: "casino_terminals",
                schema: "gaming_floor");

            migrationBuilder.DropTable(
                name: "chip_entries",
                schema: "gaming_floor");

            migrationBuilder.Sql("DROP FUNCTION IF EXISTS gaming_floor.check_chip_entry_tenant();");
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS gaming_floor.reject_chip_entry_mutation();");
            migrationBuilder.Sql("ALTER TABLE gaming_floor.ratings DROP CONSTRAINT IF EXISTS ck_ratings_seat, DROP CONSTRAINT IF EXISTS ck_ratings_chips;");
            migrationBuilder.Sql("ALTER TABLE gaming_floor.table_sessions DROP CONSTRAINT IF EXISTS ck_table_sessions_opening_stock;");

            migrationBuilder.DropIndex(
                name: "ix_ratings_tenant_id_table_id_started_at",
                schema: "gaming_floor",
                table: "ratings");

            migrationBuilder.DropIndex(
                name: "ix_ratings_table_id_seat",
                schema: "gaming_floor",
                table: "ratings");

            migrationBuilder.DropColumn(
                name: "opening_stock",
                schema: "gaming_floor",
                table: "table_sessions");

            migrationBuilder.DropColumn(
                name: "chips_in_front",
                schema: "gaming_floor",
                table: "ratings");

            migrationBuilder.DropColumn(
                name: "hand_count",
                schema: "gaming_floor",
                table: "ratings");

            migrationBuilder.DropColumn(
                name: "hand_result",
                schema: "gaming_floor",
                table: "ratings");

            migrationBuilder.DropColumn(
                name: "last_entry_at",
                schema: "gaming_floor",
                table: "ratings");

            migrationBuilder.DropColumn(
                name: "opening_chips",
                schema: "gaming_floor",
                table: "ratings");

            migrationBuilder.DropColumn(
                name: "seat",
                schema: "gaming_floor",
                table: "ratings");

            migrationBuilder.DropColumn(
                name: "total_bet",
                schema: "gaming_floor",
                table: "ratings");
        }
    }
}
