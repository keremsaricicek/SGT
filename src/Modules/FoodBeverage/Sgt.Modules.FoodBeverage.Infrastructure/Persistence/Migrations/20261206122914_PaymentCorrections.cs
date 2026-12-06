using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sgt.Modules.FoodBeverage.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PaymentCorrections : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "payment_corrections",
                schema: "fb",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tab_id = table.Column<Guid>(type: "uuid", nullable: false),
                    payment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    method = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    currency = table.Column<string>(type: "char(3)", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    player_id = table.Column<Guid>(type: "uuid", nullable: true),
                    note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    status = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    requested_by = table.Column<Guid>(type: "uuid", nullable: false),
                    requested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    decided_by = table.Column<Guid>(type: "uuid", nullable: true),
                    decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    request_terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    request_reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    request_correlation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    decision_terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    decision_reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    decision_correlation_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_payment_corrections", x => new { x.tenant_id, x.id });
                });

            migrationBuilder.CreateIndex(
                name: "ix_payment_corrections_tenant_id_tab_id",
                schema: "fb",
                table: "payment_corrections",
                columns: new[] { "tenant_id", "tab_id" });

            migrationBuilder.CreateIndex(
                name: "ux_payment_corrections_one_active",
                schema: "fb",
                table: "payment_corrections",
                columns: new[] { "tenant_id", "payment_id" },
                unique: true,
                filter: "status IN ('Pending','Approved')");

            // Spec 053: ödeme düzeltmesi dört gözlü, silinmez; yalnız Pending -> Approved/Rejected; talep ve ödeme görüntüsü değişmez.
            migrationBuilder.Sql(@"
ALTER TABLE fb.payment_corrections
    ADD CONSTRAINT ck_payment_corrections_status CHECK (status IN ('Pending','Approved','Rejected')),
    ADD CONSTRAINT ck_payment_corrections_method CHECK (method IN ('Cash','Comp','RoomCharge')),
    ADD CONSTRAINT ck_payment_corrections_amount CHECK (amount > 0),
    ADD CONSTRAINT ck_payment_corrections_currency CHECK (currency IN ('TRY','EUR','GBP','USD')),
    ADD CONSTRAINT ck_payment_corrections_decision CHECK (
        (status = 'Pending' AND decided_by IS NULL AND decided_at IS NULL AND decision_terminal IS NULL AND decision_reason_code IS NULL AND decision_correlation_id IS NULL)
        OR (status IN ('Approved','Rejected') AND decided_by IS NOT NULL AND decided_at IS NOT NULL AND decided_by <> requested_by
            AND decision_terminal IS NOT NULL AND decision_reason_code IS NOT NULL AND decision_correlation_id IS NOT NULL)),
    ADD CONSTRAINT fk_payment_corrections_payment FOREIGN KEY (tenant_id, payment_id) REFERENCES fb.tab_payments (tenant_id, id),
    ADD CONSTRAINT fk_payment_corrections_tab FOREIGN KEY (tenant_id, tab_id) REFERENCES fb.tabs (tenant_id, id);

CREATE FUNCTION fb.guard_payment_corrections() RETURNS trigger AS $$
BEGIN
    IF TG_OP = 'DELETE' THEN
        RAISE EXCEPTION 'fb.payment_corrections append-only: DELETE yasak';
    END IF;
    IF OLD.status <> 'Pending' THEN
        RAISE EXCEPTION 'fb.payment_corrections: karar verilmiş talep değiştirilemez';
    END IF;
    IF NEW.tenant_id <> OLD.tenant_id OR NEW.id <> OLD.id OR NEW.tab_id <> OLD.tab_id OR NEW.payment_id <> OLD.payment_id OR NEW.method <> OLD.method
       OR NEW.currency <> OLD.currency OR NEW.amount <> OLD.amount OR NEW.player_id IS DISTINCT FROM OLD.player_id OR NEW.note <> OLD.note
       OR NEW.requested_by <> OLD.requested_by OR NEW.requested_at <> OLD.requested_at OR NEW.request_terminal <> OLD.request_terminal
       OR NEW.request_reason_code <> OLD.request_reason_code OR NEW.request_correlation_id <> OLD.request_correlation_id THEN
        RAISE EXCEPTION 'fb.payment_corrections: talep alanları değiştirilemez';
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;
CREATE TRIGGER payment_corrections_guard BEFORE UPDATE OR DELETE ON fb.payment_corrections FOR EACH ROW EXECUTE FUNCTION fb.guard_payment_corrections();

-- Düzeltme, ödemenin gerçek türü/tutarıyla birebir aynı olmalı (ters kayıt orijinale bağlı).
CREATE FUNCTION fb.check_payment_correction() RETURNS trigger AS $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM fb.tab_payments p WHERE p.tenant_id = NEW.tenant_id AND p.id = NEW.payment_id AND p.tab_id = NEW.tab_id
                   AND p.method = NEW.method AND p.currency = NEW.currency AND p.amount = NEW.amount AND p.player_id IS NOT DISTINCT FROM NEW.player_id) THEN
        RAISE EXCEPTION 'fb.payment_corrections: ters kayıt orijinal ödemeye uymuyor';
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;
CREATE TRIGGER payment_corrections_check BEFORE INSERT ON fb.payment_corrections FOR EACH ROW EXECUTE FUNCTION fb.check_payment_correction();");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
DO $$ BEGIN
    IF EXISTS (SELECT 1 FROM fb.payment_corrections) THEN
        RAISE EXCEPTION 'F&B ödeme düzeltme kaydı var; geri dönüş yapılamaz (kayıtlar silinmez).';
    END IF;
END $$;
DROP TRIGGER IF EXISTS payment_corrections_check ON fb.payment_corrections;
DROP FUNCTION IF EXISTS fb.check_payment_correction();
DROP TRIGGER IF EXISTS payment_corrections_guard ON fb.payment_corrections;
DROP FUNCTION IF EXISTS fb.guard_payment_corrections();");

            migrationBuilder.DropTable(
                name: "payment_corrections",
                schema: "fb");
        }
    }
}
