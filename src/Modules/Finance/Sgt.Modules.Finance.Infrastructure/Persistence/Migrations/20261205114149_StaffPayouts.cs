using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sgt.Modules.Finance.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class StaffPayouts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "staff_payouts",
                schema: "finance",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    source_id = table.Column<Guid>(type: "uuid", nullable: false),
                    currency = table.Column<string>(type: "character(3)", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    correlation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    received_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    status = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    method = table.Column<string>(type: "character varying(4)", maxLength: 4, nullable: true),
                    shift_id = table.Column<Guid>(type: "uuid", nullable: true),
                    error_code = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    resolved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    resolved_by = table.Column<Guid>(type: "uuid", nullable: true),
                    resolved_terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    resolved_reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    resolved_correlation_id = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_staff_payouts", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_staff_payouts_applied_value", "status = 'Rejected' OR (amount > 0 AND currency IN ('TRY','EUR','GBP','USD'))");
                    table.CheckConstraint("ck_staff_payouts_flow", "(status = 'Applied') = (method IS NOT NULL AND resolved_at IS NOT NULL) AND (method IS NULL OR method IN ('Cash','Bank')) AND (method = 'Cash') = (shift_id IS NOT NULL) AND (status = 'Rejected') = (error_code IS NOT NULL) AND (status <> 'Pending' OR resolved_at IS NULL)");
                    table.CheckConstraint("ck_staff_payouts_kind", "kind IN ('Payroll','Advance')");
                    table.CheckConstraint("ck_staff_payouts_status", "status IN ('Pending','Applied','Rejected')");
                });

            migrationBuilder.CreateIndex(
                name: "ix_staff_payouts_tenant_id_status_received_at",
                schema: "finance",
                table: "staff_payouts",
                columns: new[] { "tenant_id", "status", "received_at" });

            // Kayıt silinmez; yalnız Pending'den Applied'a TEK yönlü karar alanları yazılabilir. Cash ise çekmece işlemi (aynı kimlik, tutar, para birimi, vardiya) bulunur.
            migrationBuilder.Sql(@"
CREATE FUNCTION finance.guard_staff_payouts() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF TG_OP = 'DELETE' THEN
        RAISE EXCEPTION 'staff_payouts kaydı silinemez.';
    END IF;
    IF OLD.status <> 'Pending' OR NEW.status <> 'Applied' THEN
        RAISE EXCEPTION 'staff_payouts yalnız Pending''den Applied''a geçebilir (tek yönlü).';
    END IF;
    IF (NEW.tenant_id, NEW.id, NEW.kind, NEW.source_id, NEW.currency, NEW.amount, NEW.actor_id, NEW.terminal, NEW.reason_code,
        NEW.correlation_id, NEW.occurred_at, NEW.received_at, NEW.error_code) IS DISTINCT FROM
       (OLD.tenant_id, OLD.id, OLD.kind, OLD.source_id, OLD.currency, OLD.amount, OLD.actor_id, OLD.terminal, OLD.reason_code,
        OLD.correlation_id, OLD.occurred_at, OLD.received_at, OLD.error_code) THEN
        RAISE EXCEPTION 'staff_payouts asıl alanları değişmez.';
    END IF;
    RETURN NEW;
END $$;
CREATE TRIGGER staff_payouts_guard BEFORE UPDATE OR DELETE ON finance.staff_payouts
FOR EACH ROW EXECUTE FUNCTION finance.guard_staff_payouts();

CREATE FUNCTION finance.check_staff_payout_transaction() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF NEW.status = 'Applied' AND NEW.method = 'Cash' AND NOT EXISTS (
        SELECT 1 FROM finance.cage_transactions t
        WHERE t.tenant_id = NEW.tenant_id AND t.id = NEW.id AND t.type = 'StaffPayout' AND t.shift_id = NEW.shift_id
          AND t.currency = NEW.currency AND t.amount = NEW.amount) THEN
        RAISE EXCEPTION 'Nakit uygulanmış personel ödemesinin çekmece işlemi yok veya uyuşmuyor: %', NEW.id;
    END IF;
    RETURN NULL;
END $$;
CREATE CONSTRAINT TRIGGER staff_payouts_has_transaction AFTER INSERT OR UPDATE ON finance.staff_payouts
DEFERRABLE INITIALLY DEFERRED
FOR EACH ROW EXECUTE FUNCTION finance.check_staff_payout_transaction();

-- Ters yön: StaffPayout türündeki her çekmece hareketi, eşleşen Uygulanmış-Nakit ödeme kaydı olmadan yazılamaz (çifte/sahte ödeme).
CREATE FUNCTION finance.check_cage_staff_payout_record() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF NEW.type = 'StaffPayout' AND NOT EXISTS (
        SELECT 1 FROM finance.staff_payouts p
        WHERE p.tenant_id = NEW.tenant_id AND p.id = NEW.id AND p.status = 'Applied' AND p.method = 'Cash'
          AND p.shift_id = NEW.shift_id AND p.currency = NEW.currency AND p.amount = NEW.amount) THEN
        RAISE EXCEPTION 'StaffPayout çekmece hareketinin eşleşen uygulanmış nakit ödeme kaydı yok: %', NEW.id;
    END IF;
    RETURN NULL;
END $$;
CREATE CONSTRAINT TRIGGER cage_transactions_staff_payout_record AFTER INSERT ON finance.cage_transactions
DEFERRABLE INITIALLY DEFERRED
FOR EACH ROW EXECUTE FUNCTION finance.check_cage_staff_payout_record();");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
DO $$ BEGIN
    IF EXISTS (SELECT 1 FROM finance.staff_payouts) THEN
        RAISE EXCEPTION 'Personel ödeme kaydı var; geri dönüş yapılamaz (kayıt silinmez).';
    END IF;
END $$;
DROP TRIGGER IF EXISTS cage_transactions_staff_payout_record ON finance.cage_transactions;
DROP FUNCTION IF EXISTS finance.check_cage_staff_payout_record();
DROP TRIGGER IF EXISTS staff_payouts_has_transaction ON finance.staff_payouts;
DROP FUNCTION IF EXISTS finance.check_staff_payout_transaction();
DROP TRIGGER IF EXISTS staff_payouts_guard ON finance.staff_payouts;
DROP FUNCTION IF EXISTS finance.guard_staff_payouts();");

            migrationBuilder.DropTable(
                name: "staff_payouts",
                schema: "finance");
        }
    }
}
