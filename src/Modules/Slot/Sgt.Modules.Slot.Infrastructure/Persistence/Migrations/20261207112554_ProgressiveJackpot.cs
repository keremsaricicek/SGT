using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sgt.Modules.Slot.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ProgressiveJackpot : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "progressive_hits",
                schema: "slot",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    jackpot_id = table.Column<Guid>(type: "uuid", nullable: false),
                    asset_number = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    status = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    awarded_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    expected_award = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    requested_by = table.Column<Guid>(type: "uuid", nullable: false),
                    requested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    requested_terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    requested_reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    requested_correlation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    decided_by = table.Column<Guid>(type: "uuid", nullable: true),
                    decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_progressive_hits", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_progressive_hits_decision", "(status = 'Pending') = (decided_by IS NULL AND decided_at IS NULL) AND (status = 'Approved') = (awarded_amount IS NOT NULL) AND expected_award > 0 AND (awarded_amount IS NULL OR awarded_amount = expected_award)");
                    table.CheckConstraint("ck_progressive_hits_four_eyes", "decided_by IS NULL OR decided_by <> requested_by");
                    table.CheckConstraint("ck_progressive_hits_status", "status IN ('Pending','Approved','Rejected')");
                });

            migrationBuilder.CreateTable(
                name: "progressive_movements",
                schema: "slot",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    jackpot_id = table.Column<Guid>(type: "uuid", nullable: false),
                    delta = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    balance_after = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    base_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    correlation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_progressive_movements", x => new { x.tenant_id, x.kind, x.request_id });
                    table.CheckConstraint("ck_progressive_movements_kind", "kind IN ('Contribution','Hit')");
                    table.CheckConstraint("ck_progressive_movements_sign", "(kind = 'Contribution' AND delta >= 0 AND base_amount > 0) OR (kind = 'Hit' AND delta < 0 AND base_amount IS NULL)");
                });

            migrationBuilder.CreateTable(
                name: "progressives",
                schema: "slot",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    level = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    currency = table.Column<string>(type: "character(3)", nullable: false),
                    seed = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    contribution_percent = table.Column<decimal>(type: "numeric(7,4)", precision: 7, scale: 4, nullable: false),
                    ceiling = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    balance = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_progressives", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_progressives_amounts", "seed >= 0 AND contribution_percent BETWEEN 0 AND 100 AND balance >= seed AND (ceiling IS NULL OR (ceiling > seed AND balance <= ceiling))");
                    table.CheckConstraint("ck_progressives_code", "code ~ '^[A-Z0-9-]{2,30}$'");
                    table.CheckConstraint("ck_progressives_currency", "currency IN ('TRY','EUR','GBP','USD')");
                    table.CheckConstraint("ck_progressives_level", "level IN ('Mini','Minor','Major','Grand')");
                });

            migrationBuilder.CreateIndex(
                name: "ix_progressive_hits_tenant_id_jackpot_id",
                schema: "slot",
                table: "progressive_hits",
                columns: new[] { "tenant_id", "jackpot_id" },
                unique: true,
                filter: "status = 'Pending'");

            migrationBuilder.CreateIndex(
                name: "ix_progressive_movements_tenant_id_jackpot_id_at",
                schema: "slot",
                table: "progressive_movements",
                columns: new[] { "tenant_id", "jackpot_id", "at" });

            migrationBuilder.CreateIndex(
                name: "ix_progressives_tenant_id_code",
                schema: "slot",
                table: "progressives",
                columns: new[] { "tenant_id", "code" },
                unique: true);

            migrationBuilder.Sql(@"
CREATE TRIGGER progressive_movements_guard BEFORE UPDATE OR DELETE ON slot.progressive_movements
FOR EACH ROW EXECUTE FUNCTION slot.reject_value_record_mutation();
CREATE TRIGGER progressive_movements_no_truncate BEFORE TRUNCATE ON slot.progressive_movements
FOR EACH STATEMENT EXECUTE FUNCTION slot.reject_value_record_mutation();
CREATE FUNCTION slot.guard_progressives() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF TG_OP = 'DELETE' THEN RAISE EXCEPTION 'progressives kaydı silinemez.'; END IF;
    IF NEW.tenant_id IS DISTINCT FROM OLD.tenant_id OR NEW.id IS DISTINCT FROM OLD.id OR NEW.code IS DISTINCT FROM OLD.code
       OR NEW.level IS DISTINCT FROM OLD.level OR NEW.currency IS DISTINCT FROM OLD.currency OR NEW.seed IS DISTINCT FROM OLD.seed
       OR NEW.contribution_percent IS DISTINCT FROM OLD.contribution_percent OR NEW.ceiling IS DISTINCT FROM OLD.ceiling THEN
        RAISE EXCEPTION 'progressives tanım alanları değişmez.';
    END IF;
    RETURN NEW;
END $$;
CREATE TRIGGER progressives_guard BEFORE UPDATE OR DELETE ON slot.progressives FOR EACH ROW EXECUTE FUNCTION slot.guard_progressives();
CREATE FUNCTION slot.guard_progressive_hits() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF TG_OP = 'DELETE' THEN RAISE EXCEPTION 'progressive_hits kaydı silinemez.'; END IF;
    IF NEW.tenant_id IS DISTINCT FROM OLD.tenant_id OR NEW.id IS DISTINCT FROM OLD.id OR NEW.jackpot_id IS DISTINCT FROM OLD.jackpot_id
       OR NEW.asset_number IS DISTINCT FROM OLD.asset_number OR NEW.requested_by IS DISTINCT FROM OLD.requested_by OR NEW.requested_at IS DISTINCT FROM OLD.requested_at THEN
        RAISE EXCEPTION 'progressive_hits istek alanları değişmez.';
    END IF;
    IF OLD.status <> 'Pending' THEN RAISE EXCEPTION 'progressive_hits karar verilmiş kayıt değişmez.'; END IF;
    RETURN NEW;
END $$;
CREATE TRIGGER progressive_hits_guard BEFORE UPDATE OR DELETE ON slot.progressive_hits FOR EACH ROW EXECUTE FUNCTION slot.guard_progressive_hits();
");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS slot.guard_progressives() CASCADE; DROP FUNCTION IF EXISTS slot.guard_progressive_hits() CASCADE;");
            migrationBuilder.DropTable(
                name: "progressive_hits",
                schema: "slot");

            migrationBuilder.DropTable(
                name: "progressive_movements",
                schema: "slot");

            migrationBuilder.DropTable(
                name: "progressives",
                schema: "slot");
        }
    }
}
