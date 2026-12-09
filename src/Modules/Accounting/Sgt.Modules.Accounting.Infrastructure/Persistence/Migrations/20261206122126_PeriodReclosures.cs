using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sgt.Modules.Accounting.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PeriodReclosures : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ux_period_reopenings_one_active",
                schema: "accounting",
                table: "period_reopenings");

            migrationBuilder.DropPrimaryKey(
                name: "pk_period_balances",
                schema: "accounting",
                table: "period_balances");

            migrationBuilder.AddColumn<int>(
                name: "generation",
                schema: "accounting",
                table: "period_balances",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddPrimaryKey(
                name: "pk_period_balances",
                schema: "accounting",
                table: "period_balances",
                columns: new[] { "tenant_id", "year", "month", "generation", "account_code", "currency" });

            migrationBuilder.CreateTable(
                name: "period_reclosures",
                schema: "accounting",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    year = table.Column<int>(type: "integer", nullable: false),
                    month = table.Column<int>(type: "integer", nullable: false),
                    reopening_id = table.Column<Guid>(type: "uuid", nullable: false),
                    generation = table.Column<int>(type: "integer", nullable: false),
                    closed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    correlation_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_period_reclosures", x => new { x.tenant_id, x.id });
                    table.ForeignKey(
                        name: "fk_period_reclosures_period_reopenings_tenant_id_reopening_id",
                        columns: x => new { x.tenant_id, x.reopening_id },
                        principalSchema: "accounting",
                        principalTable: "period_reopenings",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ux_period_reopenings_one_active",
                schema: "accounting",
                table: "period_reopenings",
                columns: new[] { "tenant_id", "year", "month" },
                unique: true,
                filter: "status = 'Pending'");

            migrationBuilder.CreateIndex(
                name: "ix_period_reclosures_tenant_id_reopening_id",
                schema: "accounting",
                table: "period_reclosures",
                columns: new[] { "tenant_id", "reopening_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_period_reclosures_tenant_id_year_month_generation",
                schema: "accounting",
                table: "period_reclosures",
                columns: new[] { "tenant_id", "year", "month", "generation" },
                unique: true);

            // Spec 052 KK6: yeniden kapatma kaydı append-only; bakiye özeti nesil bazlıdır ve yalnız kapanışla (kilit ya da yeniden kapatma) AYNI işlemde yazılır.
            migrationBuilder.Sql(@"
ALTER TABLE accounting.period_reclosures
    ADD COLUMN created_tx xid8 NOT NULL DEFAULT pg_current_xact_id(),
    ADD CONSTRAINT ck_period_reclosures_period CHECK (year BETWEEN 2000 AND 2100 AND month BETWEEN 1 AND 12),
    ADD CONSTRAINT ck_period_reclosures_generation CHECK (generation >= 1),
    ADD CONSTRAINT fk_period_reclosures_lock FOREIGN KEY (tenant_id, year, month) REFERENCES accounting.period_locks (tenant_id, year, month);
ALTER TABLE accounting.period_balances ADD CONSTRAINT ck_period_balances_generation CHECK (generation >= 0);

CREATE TRIGGER period_reclosures_append_only BEFORE UPDATE OR DELETE ON accounting.period_reclosures
FOR EACH ROW EXECUTE FUNCTION accounting.forbid_change();

-- Yeniden kapatma yalnız ilgili açma talebinin dönemine, onaylı açmaya ve sıradaki nesle yazılabilir.
CREATE FUNCTION accounting.check_reclosure() RETURNS trigger AS $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM accounting.period_reopenings r
                   WHERE r.tenant_id = NEW.tenant_id AND r.id = NEW.reopening_id AND r.year = NEW.year AND r.month = NEW.month AND r.status = 'Approved') THEN
        RAISE EXCEPTION 'period_reclosures: onaylı yeniden açma talebine uymuyor';
    END IF;
    IF NEW.generation <> COALESCE((SELECT max(c.generation) FROM accounting.period_reclosures c WHERE c.tenant_id = NEW.tenant_id AND c.year = NEW.year AND c.month = NEW.month), 0) + 1 THEN
        RAISE EXCEPTION 'period_reclosures: nesil sıradaki değil';
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;
CREATE TRIGGER period_reclosures_check BEFORE INSERT ON accounting.period_reclosures
FOR EACH ROW EXECUTE FUNCTION accounting.check_reclosure();

CREATE OR REPLACE FUNCTION accounting.check_balance_lock_same_tx() RETURNS trigger AS $$
BEGIN
    IF NEW.generation = 0 THEN
        IF NOT EXISTS (SELECT 1 FROM accounting.period_locks p
                       WHERE p.tenant_id = NEW.tenant_id AND p.year = NEW.year AND p.month = NEW.month AND p.created_tx = pg_current_xact_id()) THEN
            RAISE EXCEPTION 'Dönem bakiye özeti yalnız dönem kilidiyle aynı işlemde yazılır: %-%', NEW.year, NEW.month;
        END IF;
    ELSIF NOT EXISTS (SELECT 1 FROM accounting.period_reclosures c
                      WHERE c.tenant_id = NEW.tenant_id AND c.year = NEW.year AND c.month = NEW.month AND c.generation = NEW.generation AND c.created_tx = pg_current_xact_id()) THEN
        RAISE EXCEPTION 'Dönem bakiye özeti yalnız yeniden kapatmayla aynı işlemde yazılır: %-% nesil %', NEW.year, NEW.month, NEW.generation;
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;

-- Etkin kapalı: kilit var VE yeniden kapatılmamış onaylı açma yok.
CREATE OR REPLACE FUNCTION accounting.check_period_open() RETURNS trigger AS $$
BEGIN
    IF EXISTS (SELECT 1 FROM accounting.period_locks p WHERE p.tenant_id = NEW.tenant_id AND p.year = EXTRACT(YEAR FROM NEW.entry_date) AND p.month = EXTRACT(MONTH FROM NEW.entry_date))
       AND NOT EXISTS (SELECT 1 FROM accounting.period_reopenings r
                       WHERE r.tenant_id = NEW.tenant_id AND r.year = EXTRACT(YEAR FROM NEW.entry_date) AND r.month = EXTRACT(MONTH FROM NEW.entry_date) AND r.status = 'Approved'
                         AND NOT EXISTS (SELECT 1 FROM accounting.period_reclosures c WHERE c.tenant_id = r.tenant_id AND c.reopening_id = r.id)) THEN
        RAISE EXCEPTION 'Kapalı dönem: % tarihine yevmiye yazılamaz', NEW.entry_date;
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
DO $$ BEGIN
    IF EXISTS (SELECT 1 FROM accounting.period_reclosures) THEN
        RAISE EXCEPTION 'Dönem yeniden kapatma kaydı var; geri dönüş yapılamaz (kayıtlar silinmez).';
    END IF;
END $$;
CREATE OR REPLACE FUNCTION accounting.check_period_open() RETURNS trigger AS $$
BEGIN
    IF EXISTS (SELECT 1 FROM accounting.period_locks p WHERE p.tenant_id = NEW.tenant_id AND p.year = EXTRACT(YEAR FROM NEW.entry_date) AND p.month = EXTRACT(MONTH FROM NEW.entry_date))
       AND NOT EXISTS (SELECT 1 FROM accounting.period_reopenings r WHERE r.tenant_id = NEW.tenant_id AND r.year = EXTRACT(YEAR FROM NEW.entry_date) AND r.month = EXTRACT(MONTH FROM NEW.entry_date) AND r.status = 'Approved') THEN
        RAISE EXCEPTION 'Kapalı dönem: % tarihine yevmiye yazılamaz', NEW.entry_date;
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;
CREATE OR REPLACE FUNCTION accounting.check_balance_lock_same_tx() RETURNS trigger AS $$
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM accounting.period_locks p
        WHERE p.tenant_id = NEW.tenant_id AND p.year = NEW.year AND p.month = NEW.month AND p.created_tx = pg_current_xact_id()) THEN
        RAISE EXCEPTION 'Dönem bakiye özeti yalnız dönem kilidiyle aynı işlemde yazılır: %-%', NEW.year, NEW.month;
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;
ALTER TABLE accounting.period_balances DROP CONSTRAINT IF EXISTS ck_period_balances_generation;
DROP TRIGGER IF EXISTS period_reclosures_check ON accounting.period_reclosures;
DROP FUNCTION IF EXISTS accounting.check_reclosure();");

            migrationBuilder.DropTable(
                name: "period_reclosures",
                schema: "accounting");

            migrationBuilder.DropIndex(
                name: "ux_period_reopenings_one_active",
                schema: "accounting",
                table: "period_reopenings");

            migrationBuilder.DropPrimaryKey(
                name: "pk_period_balances",
                schema: "accounting",
                table: "period_balances");

            migrationBuilder.DropColumn(
                name: "generation",
                schema: "accounting",
                table: "period_balances");

            migrationBuilder.AddPrimaryKey(
                name: "pk_period_balances",
                schema: "accounting",
                table: "period_balances",
                columns: new[] { "tenant_id", "year", "month", "account_code", "currency" });

            migrationBuilder.CreateIndex(
                name: "ux_period_reopenings_one_active",
                schema: "accounting",
                table: "period_reopenings",
                columns: new[] { "tenant_id", "year", "month" },
                unique: true,
                filter: "status IN ('Pending','Approved')");
        }
    }
}
