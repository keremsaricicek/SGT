using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sgt.Modules.Slot.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialSlot : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "slot");

            migrationBuilder.CreateTable(
                name: "alerts",
                schema: "slot",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    machine_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    detail = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    raised_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    acknowledged_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    acknowledged_by = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_alerts", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "inbox_messages",
                schema: "slot",
                columns: table => new
                {
                    event_id = table.Column<Guid>(type: "uuid", nullable: false),
                    handler = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    processed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_inbox_messages", x => new { x.event_id, x.handler });
                });

            migrationBuilder.CreateTable(
                name: "incidents",
                schema: "slot",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    machine_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    reference = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    opened_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    opened_actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    opened_terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    opened_reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    opened_correlation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    closed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    resolution = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    closed_actor_id = table.Column<Guid>(type: "uuid", nullable: true),
                    closed_terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    closed_reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    closed_correlation_id = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_incidents", x => x.id);
                    table.CheckConstraint("ck_incidents_kind", "kind IN ('Fault','Maintenance')");
                });

            migrationBuilder.CreateTable(
                name: "machines",
                schema: "slot",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    asset_number = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    location = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    brand = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    model = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    denomination = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    currency = table.Column<string>(type: "character(3)", fixedLength: true, maxLength: 3, nullable: false),
                    theoretical_hold_percent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    last_read_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    last_coin_in = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    last_coin_out = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    last_jackpot = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    last_games_played = table.Column<long>(type: "bigint", nullable: true),
                    last_cash_drop = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_machines", x => x.id);
                    table.CheckConstraint("ck_machines_currency", "currency IN ('TRY','EUR','GBP','USD')");
                    table.CheckConstraint("ck_machines_denomination", "denomination > 0");
                    table.CheckConstraint("ck_machines_theoretical_hold", "theoretical_hold_percent BETWEEN 0 AND 100");
                });

            migrationBuilder.CreateTable(
                name: "meter_adjustments",
                schema: "slot",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    machine_id = table.Column<Guid>(type: "uuid", nullable: false),
                    business_date = table.Column<DateOnly>(type: "date", nullable: false),
                    delta_coin_in = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    delta_coin_out = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    delta_jackpot = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    delta_games_played = table.Column<long>(type: "bigint", nullable: false),
                    delta_cash_drop = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    reference = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    correlation_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_meter_adjustments", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "meter_readings",
                schema: "slot",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    machine_id = table.Column<Guid>(type: "uuid", nullable: false),
                    read_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    coin_in = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    coin_out = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    jackpot = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    games_played = table.Column<long>(type: "bigint", nullable: false),
                    cash_drop = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    delta_coin_in = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    delta_coin_out = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    delta_jackpot = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    delta_games_played = table.Column<long>(type: "bigint", nullable: false),
                    delta_cash_drop = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    method = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    reference = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    is_reset = table.Column<bool>(type: "boolean", nullable: false),
                    note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    correlation_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_meter_readings", x => x.id);
                    table.CheckConstraint("ck_meter_readings_method", "method IN ('Manual','Import','Device')");
                    table.CheckConstraint("ck_meter_readings_non_negative", "coin_in >= 0 AND coin_out >= 0 AND jackpot >= 0 AND cash_drop >= 0 AND games_played >= 0");
                });

            migrationBuilder.CreateTable(
                name: "outbox_messages",
                schema: "slot",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    type = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    payload = table.Column<string>(type: "jsonb", nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    next_attempt_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    processed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    attempts = table.Column<int>(type: "integer", nullable: false),
                    last_error = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    dead_lettered = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_outbox_messages", x => x.id);
                });

            // Makine ve tür başına en çok bir AÇIK uyarı (yarış durumunda ikinci ekleme unique ihlali verir).
            migrationBuilder.CreateIndex(
                name: "ix_alerts_tenant_id_machine_id_kind",
                schema: "slot",
                table: "alerts",
                columns: new[] { "tenant_id", "machine_id", "kind" },
                unique: true,
                filter: "acknowledged_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_alerts_tenant_id_raised_at",
                schema: "slot",
                table: "alerts",
                columns: new[] { "tenant_id", "raised_at" });

            migrationBuilder.CreateIndex(
                name: "ix_incidents_tenant_id_machine_id_opened_at",
                schema: "slot",
                table: "incidents",
                columns: new[] { "tenant_id", "machine_id", "opened_at" });

            migrationBuilder.CreateIndex(
                name: "ix_incidents_tenant_id_reference",
                schema: "slot",
                table: "incidents",
                columns: new[] { "tenant_id", "reference" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_machines_tenant_id_asset_number",
                schema: "slot",
                table: "machines",
                columns: new[] { "tenant_id", "asset_number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_meter_adjustments_tenant_id_business_date",
                schema: "slot",
                table: "meter_adjustments",
                columns: new[] { "tenant_id", "business_date" });

            migrationBuilder.CreateIndex(
                name: "ix_meter_adjustments_tenant_id_reference",
                schema: "slot",
                table: "meter_adjustments",
                columns: new[] { "tenant_id", "reference" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_meter_readings_machine_id_read_at",
                schema: "slot",
                table: "meter_readings",
                columns: new[] { "machine_id", "read_at" });

            migrationBuilder.CreateIndex(
                name: "ix_meter_readings_tenant_id_read_at",
                schema: "slot",
                table: "meter_readings",
                columns: new[] { "tenant_id", "read_at" });

            migrationBuilder.CreateIndex(
                name: "ix_meter_readings_tenant_id_reference",
                schema: "slot",
                table: "meter_readings",
                columns: new[] { "tenant_id", "reference" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_outbox_messages_next_attempt_at",
                schema: "slot",
                table: "outbox_messages",
                column: "next_attempt_at",
                filter: "processed_at IS NULL AND dead_lettered = false");

            migrationBuilder.CreateIndex(
                name: "ix_outbox_messages_tenant_id_dead_lettered",
                schema: "slot",
                table: "outbox_messages",
                columns: new[] { "tenant_id", "dead_lettered" });

            // Sayaç okumaları ve düzeltmeleri değiştirilemez ve silinemez; düzeltme yeni bir kayıtla yapılır.
            migrationBuilder.Sql(@"
CREATE FUNCTION slot.reject_value_record_mutation() RETURNS trigger AS $$
BEGIN
    RAISE EXCEPTION '% append-only: % yasak', TG_TABLE_NAME, TG_OP;
END;
$$ LANGUAGE plpgsql;

CREATE TRIGGER meter_readings_append_only
BEFORE UPDATE OR DELETE ON slot.meter_readings
FOR EACH ROW EXECUTE FUNCTION slot.reject_value_record_mutation();

CREATE TRIGGER meter_adjustments_append_only
BEFORE UPDATE OR DELETE ON slot.meter_adjustments
FOR EACH ROW EXECUTE FUNCTION slot.reject_value_record_mutation();

-- TRUNCATE satır tetikleyicilerini atlar; değer kayıtlarında ayrıca yasaklanır.
CREATE TRIGGER meter_readings_no_truncate
BEFORE TRUNCATE ON slot.meter_readings
FOR EACH STATEMENT EXECUTE FUNCTION slot.reject_value_record_mutation();

CREATE TRIGGER meter_adjustments_no_truncate
BEFORE TRUNCATE ON slot.meter_adjustments
FOR EACH STATEMENT EXECUTE FUNCTION slot.reject_value_record_mutation();");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Down yalnız geliştirme/test içindir (ADR-0007: üretimde geri dönüş pg_dump yedeğinden; ileri düzeltme migration'ı yazılır).
            // Aşağıda tablolar (ve içindeki veri) düşürüldüğü için canlı veride çalıştırılmamalıdır.
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS meter_adjustments_no_truncate ON slot.meter_adjustments;");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS meter_readings_no_truncate ON slot.meter_readings;");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS meter_adjustments_append_only ON slot.meter_adjustments;");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS meter_readings_append_only ON slot.meter_readings;");
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS slot.reject_value_record_mutation();");

            migrationBuilder.DropTable(
                name: "alerts",
                schema: "slot");

            migrationBuilder.DropTable(
                name: "inbox_messages",
                schema: "slot");

            migrationBuilder.DropTable(
                name: "incidents",
                schema: "slot");

            migrationBuilder.DropTable(
                name: "machines",
                schema: "slot");

            migrationBuilder.DropTable(
                name: "meter_adjustments",
                schema: "slot");

            migrationBuilder.DropTable(
                name: "meter_readings",
                schema: "slot");

            migrationBuilder.DropTable(
                name: "outbox_messages",
                schema: "slot");
        }
    }
}
