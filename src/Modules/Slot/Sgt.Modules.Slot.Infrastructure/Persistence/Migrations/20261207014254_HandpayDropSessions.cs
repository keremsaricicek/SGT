using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sgt.Modules.Slot.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class HandpayDropSessions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "drop_counts",
                schema: "slot",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    machine_id = table.Column<Guid>(type: "uuid", nullable: false),
                    asset_number = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    currency = table.Column<string>(type: "character(3)", nullable: false),
                    business_date = table.Column<DateOnly>(type: "date", nullable: false),
                    counted = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    meter_drop = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    previous_meter_drop = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    variance = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    over_threshold = table.Column<bool>(type: "boolean", nullable: false),
                    note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    correlation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    counted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_drop_counts", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_drop_counts_amounts", "counted >= 0 AND meter_drop >= 0 AND (previous_meter_drop IS NULL OR previous_meter_drop >= 0)");
                    table.CheckConstraint("ck_drop_counts_currency", "currency IN ('TRY','EUR','GBP','USD')");
                    table.CheckConstraint("ck_drop_counts_variance", "(previous_meter_drop IS NULL) = (variance IS NULL) AND (variance IS NOT NULL OR NOT over_threshold)");
                });

            migrationBuilder.CreateTable(
                name: "handpays",
                schema: "slot",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    asset_number = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    kind = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    currency = table.Column<string>(type: "character(3)", nullable: false),
                    gross_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    tax_percent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    tax_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    player_id = table.Column<Guid>(type: "uuid", nullable: true),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    status = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    requested_by = table.Column<Guid>(type: "uuid", nullable: false),
                    requested_terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    requested_reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    requested_correlation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    requested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    decided_by = table.Column<Guid>(type: "uuid", nullable: true),
                    decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    decided_terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    decided_reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    decided_correlation_id = table.Column<Guid>(type: "uuid", nullable: true),
                    paid_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_handpays", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_handpays_amounts", "gross_amount > 0 AND tax_percent >= 0 AND tax_percent < 100 AND tax_amount >= 0 AND tax_amount < gross_amount");
                    table.CheckConstraint("ck_handpays_currency", "currency IN ('TRY','EUR','GBP','USD')");
                    table.CheckConstraint("ck_handpays_decision", "(status = 'Pending') = (decided_by IS NULL AND decided_at IS NULL AND decided_terminal IS NULL AND decided_reason_code IS NULL AND decided_correlation_id IS NULL)");
                    table.CheckConstraint("ck_handpays_four_eyes", "decided_by IS NULL OR decided_by <> requested_by");
                    table.CheckConstraint("ck_handpays_kind", "kind IN ('Jackpot','CancelCredit')");
                    table.CheckConstraint("ck_handpays_paid", "(status = 'Paid') = (paid_at IS NOT NULL)");
                    table.CheckConstraint("ck_handpays_status", "status IN ('Pending','Approved','Rejected','Paid')");
                });

            migrationBuilder.CreateTable(
                name: "slot_sessions",
                schema: "slot",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    player_id = table.Column<Guid>(type: "uuid", nullable: false),
                    machine_id = table.Column<Guid>(type: "uuid", nullable: false),
                    asset_number = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    currency = table.Column<string>(type: "character(3)", nullable: false),
                    theoretical_hold = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    start_coin_in = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    start_coin_out = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    start_jackpot = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    start_games = table.Column<long>(type: "bigint", nullable: false),
                    start_drop = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    start_actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    start_terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    start_reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    start_correlation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    ended_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    end_coin_in = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    end_coin_out = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    end_jackpot = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    end_games = table.Column<long>(type: "bigint", nullable: true),
                    end_drop = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    end_actor_id = table.Column<Guid>(type: "uuid", nullable: true),
                    end_terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    end_reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    end_correlation_id = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_slot_sessions", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_slot_sessions_currency", "currency IN ('TRY','EUR','GBP','USD')");
                    table.CheckConstraint("ck_slot_sessions_end", "(ended_at IS NULL) = (end_coin_in IS NULL AND end_coin_out IS NULL AND end_jackpot IS NULL AND end_games IS NULL AND end_drop IS NULL AND end_actor_id IS NULL AND end_terminal IS NULL AND end_reason_code IS NULL AND end_correlation_id IS NULL)");
                    table.CheckConstraint("ck_slot_sessions_monotonic", "ended_at IS NULL OR (end_coin_in >= start_coin_in AND end_coin_out >= start_coin_out AND end_jackpot >= start_jackpot AND end_games >= start_games AND ended_at >= started_at)");
                    table.CheckConstraint("ck_slot_sessions_start", "start_coin_in >= 0 AND start_coin_out >= 0 AND start_jackpot >= 0 AND start_games >= 0 AND start_drop >= 0 AND theoretical_hold BETWEEN 0 AND 100");
                });

            migrationBuilder.CreateTable(
                name: "source_ingests",
                schema: "slot",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    reference = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    ingested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_source_ingests", x => new { x.tenant_id, x.source, x.reference });
                });

            migrationBuilder.CreateTable(
                name: "vendor_machine_maps",
                schema: "slot",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    vendor_machine_id = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    asset_number = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    correlation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    mapped_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_vendor_machine_maps", x => new { x.tenant_id, x.source, x.vendor_machine_id });
                });

            migrationBuilder.CreateTable(
                name: "drop_count_reversals",
                schema: "slot",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    count_id = table.Column<Guid>(type: "uuid", nullable: false),
                    note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    status = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    requested_by = table.Column<Guid>(type: "uuid", nullable: false),
                    requested_terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    requested_reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    requested_correlation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    requested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    decided_by = table.Column<Guid>(type: "uuid", nullable: true),
                    decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    decided_terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    decided_reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    decided_correlation_id = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_drop_count_reversals", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_drop_reversals_decision", "(status = 'Pending') = (decided_by IS NULL AND decided_at IS NULL AND decided_terminal IS NULL AND decided_reason_code IS NULL AND decided_correlation_id IS NULL)");
                    table.CheckConstraint("ck_drop_reversals_four_eyes", "decided_by IS NULL OR decided_by <> requested_by");
                    table.CheckConstraint("ck_drop_reversals_status", "status IN ('Pending','Approved','Rejected')");
                    table.ForeignKey(
                        name: "fk_drop_count_reversals_drop_counts_tenant_id_count_id",
                        columns: x => new { x.tenant_id, x.count_id },
                        principalSchema: "slot",
                        principalTable: "drop_counts",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_drop_count_reversals_tenant_id_count_id",
                schema: "slot",
                table: "drop_count_reversals",
                columns: new[] { "tenant_id", "count_id" },
                unique: true,
                filter: "status <> 'Rejected'");

            migrationBuilder.CreateIndex(
                name: "ix_drop_count_reversals_tenant_id_status_requested_at",
                schema: "slot",
                table: "drop_count_reversals",
                columns: new[] { "tenant_id", "status", "requested_at" });

            migrationBuilder.CreateIndex(
                name: "ix_drop_counts_tenant_id_machine_id_counted_at",
                schema: "slot",
                table: "drop_counts",
                columns: new[] { "tenant_id", "machine_id", "counted_at" });

            migrationBuilder.CreateIndex(
                name: "ix_handpays_tenant_id_status_requested_at",
                schema: "slot",
                table: "handpays",
                columns: new[] { "tenant_id", "status", "requested_at" });

            migrationBuilder.CreateIndex(
                name: "ix_slot_sessions_tenant_id_machine_id",
                schema: "slot",
                table: "slot_sessions",
                columns: new[] { "tenant_id", "machine_id" },
                unique: true,
                filter: "ended_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_slot_sessions_tenant_id_player_id",
                schema: "slot",
                table: "slot_sessions",
                columns: new[] { "tenant_id", "player_id" },
                unique: true,
                filter: "ended_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_slot_sessions_tenant_id_player_id_started_at",
                schema: "slot",
                table: "slot_sessions",
                columns: new[] { "tenant_id", "player_id", "started_at" });
            migrationBuilder.Sql(@"
CREATE FUNCTION slot.guard_handpays() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF TG_OP = 'DELETE' THEN RAISE EXCEPTION 'handpays kaydı silinemez.'; END IF;
    IF NEW.tenant_id IS DISTINCT FROM OLD.tenant_id OR NEW.id IS DISTINCT FROM OLD.id OR NEW.asset_number IS DISTINCT FROM OLD.asset_number
       OR NEW.kind IS DISTINCT FROM OLD.kind OR NEW.currency IS DISTINCT FROM OLD.currency OR NEW.gross_amount IS DISTINCT FROM OLD.gross_amount
       OR NEW.tax_percent IS DISTINCT FROM OLD.tax_percent OR NEW.tax_amount IS DISTINCT FROM OLD.tax_amount OR NEW.player_id IS DISTINCT FROM OLD.player_id
       OR NEW.occurred_at IS DISTINCT FROM OLD.occurred_at OR NEW.note IS DISTINCT FROM OLD.note OR NEW.requested_by IS DISTINCT FROM OLD.requested_by
       OR NEW.requested_at IS DISTINCT FROM OLD.requested_at THEN
        RAISE EXCEPTION 'handpays asıl alanları değişmez.';
    END IF;
    IF NOT ((OLD.status = 'Pending' AND NEW.status IN ('Approved','Rejected')) OR (OLD.status = 'Approved' AND NEW.status = 'Paid')) THEN
        RAISE EXCEPTION 'handpays durumu yalnız Pending->Approved/Rejected, Approved->Paid olabilir.';
    END IF;
    IF OLD.status <> 'Pending' AND (NEW.decided_by IS DISTINCT FROM OLD.decided_by OR NEW.decided_at IS DISTINCT FROM OLD.decided_at) THEN
        RAISE EXCEPTION 'handpays karar alanları değişmez.';
    END IF;
    RETURN NEW;
END $$;
CREATE TRIGGER handpays_guard BEFORE UPDATE OR DELETE ON slot.handpays FOR EACH ROW EXECUTE FUNCTION slot.guard_handpays();
CREATE TRIGGER handpays_no_truncate BEFORE TRUNCATE ON slot.handpays FOR EACH STATEMENT EXECUTE FUNCTION slot.reject_value_record_mutation();

CREATE FUNCTION slot.guard_drop_reversals() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF TG_OP = 'DELETE' THEN RAISE EXCEPTION 'drop_count_reversals kaydı silinemez.'; END IF;
    IF NEW.tenant_id IS DISTINCT FROM OLD.tenant_id OR NEW.id IS DISTINCT FROM OLD.id OR NEW.count_id IS DISTINCT FROM OLD.count_id
       OR NEW.note IS DISTINCT FROM OLD.note OR NEW.requested_by IS DISTINCT FROM OLD.requested_by OR NEW.requested_at IS DISTINCT FROM OLD.requested_at THEN
        RAISE EXCEPTION 'drop_count_reversals asıl alanları değişmez.';
    END IF;
    IF NOT (OLD.status = 'Pending' AND NEW.status IN ('Approved','Rejected')) THEN
        RAISE EXCEPTION 'drop_count_reversals yalnız Pending durumundan karara geçer.';
    END IF;
    RETURN NEW;
END $$;
CREATE TRIGGER drop_reversals_guard BEFORE UPDATE OR DELETE ON slot.drop_count_reversals FOR EACH ROW EXECUTE FUNCTION slot.guard_drop_reversals();
CREATE TRIGGER drop_reversals_no_truncate BEFORE TRUNCATE ON slot.drop_count_reversals FOR EACH STATEMENT EXECUTE FUNCTION slot.reject_value_record_mutation();

CREATE TRIGGER drop_counts_append_only BEFORE UPDATE OR DELETE ON slot.drop_counts FOR EACH ROW EXECUTE FUNCTION slot.reject_value_record_mutation();
CREATE TRIGGER drop_counts_no_truncate BEFORE TRUNCATE ON slot.drop_counts FOR EACH STATEMENT EXECUTE FUNCTION slot.reject_value_record_mutation();
CREATE TRIGGER source_ingests_append_only BEFORE UPDATE OR DELETE ON slot.source_ingests FOR EACH ROW EXECUTE FUNCTION slot.reject_value_record_mutation();
CREATE TRIGGER source_ingests_no_truncate BEFORE TRUNCATE ON slot.source_ingests FOR EACH STATEMENT EXECUTE FUNCTION slot.reject_value_record_mutation();

CREATE FUNCTION slot.guard_slot_sessions() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF TG_OP = 'DELETE' THEN RAISE EXCEPTION 'slot_sessions kaydı silinemez.'; END IF;
    IF NEW.tenant_id IS DISTINCT FROM OLD.tenant_id OR NEW.id IS DISTINCT FROM OLD.id OR NEW.player_id IS DISTINCT FROM OLD.player_id
       OR NEW.machine_id IS DISTINCT FROM OLD.machine_id OR NEW.started_at IS DISTINCT FROM OLD.started_at OR NEW.theoretical_hold IS DISTINCT FROM OLD.theoretical_hold
       OR NEW.start_coin_in IS DISTINCT FROM OLD.start_coin_in OR NEW.start_coin_out IS DISTINCT FROM OLD.start_coin_out
       OR NEW.start_jackpot IS DISTINCT FROM OLD.start_jackpot OR NEW.start_games IS DISTINCT FROM OLD.start_games OR NEW.start_drop IS DISTINCT FROM OLD.start_drop THEN
        RAISE EXCEPTION 'slot_sessions başlangıç alanları değişmez.';
    END IF;
    IF OLD.ended_at IS NOT NULL THEN RAISE EXCEPTION 'Kapanmış slot oturumu değişmez.'; END IF;
    RETURN NEW;
END $$;
CREATE TRIGGER slot_sessions_guard BEFORE UPDATE OR DELETE ON slot.slot_sessions FOR EACH ROW EXECUTE FUNCTION slot.guard_slot_sessions();
CREATE TRIGGER slot_sessions_no_truncate BEFORE TRUNCATE ON slot.slot_sessions FOR EACH STATEMENT EXECUTE FUNCTION slot.reject_value_record_mutation();");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "drop_count_reversals",
                schema: "slot");

            migrationBuilder.DropTable(
                name: "handpays",
                schema: "slot");

            migrationBuilder.DropTable(
                name: "slot_sessions",
                schema: "slot");

            migrationBuilder.DropTable(
                name: "source_ingests",
                schema: "slot");

            migrationBuilder.DropTable(
                name: "vendor_machine_maps",
                schema: "slot");

            migrationBuilder.DropTable(
                name: "drop_counts",
                schema: "slot");
        }
    }
}
