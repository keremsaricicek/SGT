using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sgt.Modules.Accounting.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PeriodReopenings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "period_reopenings",
                schema: "accounting",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    year = table.Column<int>(type: "integer", nullable: false),
                    month = table.Column<int>(type: "integer", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    correlation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    requested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    status = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    decided_by = table.Column<Guid>(type: "uuid", nullable: true),
                    decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    decision_terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    decision_reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    decision_correlation_id = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_period_reopenings", x => new { x.tenant_id, x.id });
                });

            migrationBuilder.CreateIndex(
                name: "ix_period_reopenings_tenant_id_requested_at_id",
                schema: "accounting",
                table: "period_reopenings",
                columns: new[] { "tenant_id", "requested_at", "id" });

            migrationBuilder.CreateIndex(
                name: "ux_period_reopenings_one_active",
                schema: "accounting",
                table: "period_reopenings",
                columns: new[] { "tenant_id", "year", "month" },
                unique: true,
                filter: "status IN ('Pending','Approved')");

            // Spec 052: kilit silinmez; yeniden açma ayrı, dört gözlü kayıttır. Onaylı talep varsa dönem etkin açıktır.
            migrationBuilder.Sql(@"
ALTER TABLE accounting.period_reopenings
    ADD CONSTRAINT ck_period_reopenings_period CHECK (year BETWEEN 2000 AND 2100 AND month BETWEEN 1 AND 12),
    ADD CONSTRAINT ck_period_reopenings_status CHECK (status IN ('Pending','Approved','Rejected')),
    ADD CONSTRAINT fk_period_reopenings_lock FOREIGN KEY (tenant_id, year, month) REFERENCES accounting.period_locks (tenant_id, year, month),
    ADD CONSTRAINT ck_period_reopenings_decision CHECK (
        (status = 'Pending' AND decided_by IS NULL AND decided_at IS NULL AND decision_terminal IS NULL AND decision_reason_code IS NULL AND decision_correlation_id IS NULL)
        OR (status IN ('Approved','Rejected') AND decided_by IS NOT NULL AND decided_at IS NOT NULL AND decided_by <> actor_id AND decision_terminal IS NOT NULL
            AND decision_reason_code IS NOT NULL AND decision_correlation_id IS NOT NULL));

CREATE TRIGGER period_reopenings_no_delete BEFORE DELETE ON accounting.period_reopenings
FOR EACH ROW EXECUTE FUNCTION accounting.forbid_change();

-- Karar tablosu: yalnız Pending -> Approved/Rejected; istek alanları değişmez.
CREATE FUNCTION accounting.guard_period_reopenings() RETURNS trigger AS $$
BEGIN
    IF OLD.status <> 'Pending' OR NEW.status NOT IN ('Approved','Rejected')
       OR ROW(NEW.tenant_id, NEW.id, NEW.year, NEW.month, NEW.requested_at, NEW.actor_id, NEW.terminal, NEW.reason_code, NEW.correlation_id)
          IS DISTINCT FROM ROW(OLD.tenant_id, OLD.id, OLD.year, OLD.month, OLD.requested_at, OLD.actor_id, OLD.terminal, OLD.reason_code, OLD.correlation_id) THEN
        RAISE EXCEPTION 'period_reopenings: karar sonrası değişiklik yasak';
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;
CREATE TRIGGER period_reopenings_guard BEFORE UPDATE ON accounting.period_reopenings
FOR EACH ROW EXECUTE FUNCTION accounting.guard_period_reopenings();

-- Kapalı dönem kontrolü: kilitli VE onaylı yeniden açması olmayan aya yevmiye yazılamaz.
CREATE OR REPLACE FUNCTION accounting.check_period_open() RETURNS trigger AS $$
BEGIN
    IF EXISTS (SELECT 1 FROM accounting.period_locks p WHERE p.tenant_id = NEW.tenant_id AND p.year = EXTRACT(YEAR FROM NEW.entry_date) AND p.month = EXTRACT(MONTH FROM NEW.entry_date))
       AND NOT EXISTS (SELECT 1 FROM accounting.period_reopenings r WHERE r.tenant_id = NEW.tenant_id AND r.year = EXTRACT(YEAR FROM NEW.entry_date) AND r.month = EXTRACT(MONTH FROM NEW.entry_date) AND r.status = 'Approved') THEN
        RAISE EXCEPTION 'Kapalı dönem: % tarihine yevmiye yazılamaz', NEW.entry_date;
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Yeniden açma kaydı (denetim kanıtı) varken geri dönülmez; kayıtlar silinmez.
            migrationBuilder.Sql(@"
DO $$ BEGIN
    IF EXISTS (SELECT 1 FROM accounting.period_reopenings) THEN
        RAISE EXCEPTION 'Dönem yeniden açma kaydı var; geri dönüş yapılamaz (kayıtlar silinmez).';
    END IF;
END $$;
CREATE OR REPLACE FUNCTION accounting.check_period_open() RETURNS trigger AS $$
BEGIN
    IF EXISTS (SELECT 1 FROM accounting.period_locks p WHERE p.tenant_id = NEW.tenant_id AND p.year = EXTRACT(YEAR FROM NEW.entry_date) AND p.month = EXTRACT(MONTH FROM NEW.entry_date)) THEN
        RAISE EXCEPTION 'Kapalı dönem: % tarihine yevmiye yazılamaz', NEW.entry_date;
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;
DROP TRIGGER IF EXISTS period_reopenings_guard ON accounting.period_reopenings;
DROP FUNCTION IF EXISTS accounting.guard_period_reopenings();");

            migrationBuilder.DropTable(
                name: "period_reopenings",
                schema: "accounting");
        }
    }
}
