using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sgt.Modules.Hotel.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddFolio : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "folios",
                schema: "hotel",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    currency = table.Column<string>(type: "char(3)", nullable: false),
                    status = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    opened_by = table.Column<Guid>(type: "uuid", nullable: false),
                    opened_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    closed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    closed_by = table.Column<Guid>(type: "uuid", nullable: true),
                    debit_total = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    credit_total = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    touch = table.Column<int>(type: "integer", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_folios", x => new { x.tenant_id, x.id });
                    table.ForeignKey(
                        name: "fk_folios_reservations_tenant_id_id",
                        columns: x => new { x.tenant_id, x.id },
                        principalSchema: "hotel",
                        principalTable: "reservations",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "tax_rate_proposals",
                schema: "hotel",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    rate_percent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    status = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    proposed_by = table.Column<Guid>(type: "uuid", nullable: false),
                    proposed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    propose_terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    propose_reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    propose_correlation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    decided_by = table.Column<Guid>(type: "uuid", nullable: true),
                    decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    decision_terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    decision_reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    decision_correlation_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_tax_rate_proposals", x => new { x.tenant_id, x.id });
                });

            migrationBuilder.CreateTable(
                name: "folio_entries",
                schema: "hotel",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    folio_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(14)", maxLength: 14, nullable: false),
                    direction = table.Column<string>(type: "character varying(6)", maxLength: 6, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    tax_rate_percent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    description = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    night_date = table.Column<DateOnly>(type: "date", nullable: true),
                    source_id = table.Column<Guid>(type: "uuid", nullable: true),
                    reverses_entry_id = table.Column<Guid>(type: "uuid", nullable: true),
                    is_deposit = table.Column<bool>(type: "boolean", nullable: false),
                    original_currency = table.Column<string>(type: "char(3)", nullable: true),
                    original_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    rate = table.Column<decimal>(type: "numeric(18,8)", precision: 18, scale: 8, nullable: true),
                    player_id = table.Column<Guid>(type: "uuid", nullable: true),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    correlation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_folio_entries", x => new { x.tenant_id, x.id });
                    table.ForeignKey(
                        name: "fk_folio_entries_folios_tenant_id_folio_id",
                        columns: x => new { x.tenant_id, x.folio_id },
                        principalSchema: "hotel",
                        principalTable: "folios",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "folio_reversals",
                schema: "hotel",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    folio_id = table.Column<Guid>(type: "uuid", nullable: false),
                    entry_id = table.Column<Guid>(type: "uuid", nullable: false),
                    note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    status = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    requested_by = table.Column<Guid>(type: "uuid", nullable: false),
                    requested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    request_terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    request_reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    request_correlation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    decided_by = table.Column<Guid>(type: "uuid", nullable: true),
                    decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    decision_terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    decision_reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    decision_correlation_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_folio_reversals", x => new { x.tenant_id, x.id });
                    table.ForeignKey(
                        name: "fk_folio_reversals_folios_tenant_id_folio_id",
                        columns: x => new { x.tenant_id, x.folio_id },
                        principalSchema: "hotel",
                        principalTable: "folios",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_folio_entries_tenant_id_folio_id_at",
                schema: "hotel",
                table: "folio_entries",
                columns: new[] { "tenant_id", "folio_id", "at" });

            migrationBuilder.CreateIndex(
                name: "ix_folio_entries_tenant_id_player_id",
                schema: "hotel",
                table: "folio_entries",
                columns: new[] { "tenant_id", "player_id" },
                filter: "player_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ux_folio_entries_night_once",
                schema: "hotel",
                table: "folio_entries",
                columns: new[] { "tenant_id", "folio_id", "night_date" },
                unique: true,
                filter: "night_date IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ux_folio_entries_one_reversal",
                schema: "hotel",
                table: "folio_entries",
                columns: new[] { "tenant_id", "reverses_entry_id" },
                unique: true,
                filter: "reverses_entry_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ux_folio_entries_source_once",
                schema: "hotel",
                table: "folio_entries",
                columns: new[] { "tenant_id", "source_id" },
                unique: true,
                filter: "source_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_folio_reversals_tenant_id_folio_id",
                schema: "hotel",
                table: "folio_reversals",
                columns: new[] { "tenant_id", "folio_id" });

            // Aynı kalem için en çok bir BEKLEYEN düzeltme talebi; kalem FK'si (kalem silinemez).
            migrationBuilder.CreateIndex(
                name: "ux_folio_reversals_one_pending",
                schema: "hotel",
                table: "folio_reversals",
                columns: new[] { "tenant_id", "entry_id" },
                unique: true,
                filter: "status = 'Pending'");

            migrationBuilder.AddForeignKey(
                name: "fk_folio_reversals_folio_entries_tenant_id_entry_id",
                schema: "hotel",
                table: "folio_reversals",
                columns: new[] { "tenant_id", "entry_id" },
                principalSchema: "hotel",
                principalTable: "folio_entries",
                principalColumns: new[] { "tenant_id", "id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.CreateIndex(
                name: "ix_tax_rate_proposals_tenant_id_decided_at",
                schema: "hotel",
                table: "tax_rate_proposals",
                columns: new[] { "tenant_id", "decided_at" });

            migrationBuilder.Sql(@"
ALTER TABLE hotel.folios
    ADD CONSTRAINT ck_folios_currency CHECK (currency IN ('TRY','EUR','GBP','USD')),
    ADD CONSTRAINT ck_folios_status CHECK (status IN ('Open','Closed')),
    ADD CONSTRAINT ck_folios_totals CHECK (debit_total >= 0 AND credit_total >= 0),
    ADD CONSTRAINT ck_folios_closed CHECK ((status = 'Closed') = (closed_at IS NOT NULL));

ALTER TABLE hotel.folio_entries
    ADD CONSTRAINT ck_folio_entries_kind CHECK (kind IN ('RoomCharge','FoodBeverage','Spa','MeetingRoom','Laundry','Other','Cash','Card','BankTransfer','Comp')),
    ADD CONSTRAINT ck_folio_entries_direction CHECK (direction IN ('Debit','Credit')),
    ADD CONSTRAINT ck_folio_entries_amount CHECK (amount > 0),
    ADD CONSTRAINT ck_folio_entries_tax CHECK (tax_rate_percent >= 0 AND tax_rate_percent <= 100),
    ADD CONSTRAINT ck_folio_entries_original CHECK (
        (original_currency IS NULL AND original_amount IS NULL AND rate IS NULL)
        OR (original_currency IN ('TRY','EUR','GBP','USD') AND original_amount > 0 AND rate > 0)),
    ADD CONSTRAINT ck_folio_entries_night CHECK (night_date IS NULL OR kind = 'RoomCharge');

ALTER TABLE hotel.folio_reversals
    ADD CONSTRAINT ck_folio_reversals_status CHECK (status IN ('Pending','Approved','Rejected')),
    ADD CONSTRAINT ck_folio_reversals_four_eyes CHECK (decided_by IS NULL OR decided_by <> requested_by);
ALTER TABLE hotel.tax_rate_proposals
    ADD CONSTRAINT ck_tax_rate_proposals_four_eyes CHECK (decided_by IS NULL OR decided_by <> proposed_by),
    ADD CONSTRAINT ck_tax_rate_proposals_status CHECK (status IN ('Pending','Approved','Rejected')),
    ADD CONSTRAINT ck_tax_rate_proposals_rate CHECK (rate_percent >= 0 AND rate_percent <= 100);

-- Folio kalemleri append-only: UPDATE/DELETE yasak (düzeltme ters kayıtla).
CREATE TRIGGER folio_entries_immutable BEFORE UPDATE OR DELETE ON hotel.folio_entries FOR EACH ROW EXECUTE FUNCTION hotel.forbid_change();

-- Yeni kalem: folio açık olmalı; ters kayıt aynı folioda, karşı yönde, aynı tutarda ve ters kayıt olmayan bir kaleme olmalı.
CREATE FUNCTION hotel.check_folio_entry() RETURNS trigger AS $$
DECLARE
    f_status text;
    orig hotel.folio_entries%ROWTYPE;
BEGIN
    SELECT status INTO f_status FROM hotel.folios WHERE tenant_id = NEW.tenant_id AND id = NEW.folio_id;
    IF f_status IS DISTINCT FROM 'Open' THEN
        RAISE EXCEPTION 'hotel.folio_entries: kapalı veya olmayan folioya kalem eklenemez';
    END IF;
    IF NEW.reverses_entry_id IS NOT NULL THEN
        SELECT * INTO orig FROM hotel.folio_entries WHERE tenant_id = NEW.tenant_id AND id = NEW.reverses_entry_id;
        IF NOT FOUND OR orig.folio_id <> NEW.folio_id OR orig.reverses_entry_id IS NOT NULL
           OR orig.direction = NEW.direction OR orig.amount <> NEW.amount OR orig.kind <> NEW.kind THEN
            RAISE EXCEPTION 'hotel.folio_entries: geçersiz ters kayıt';
        END IF;
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;
CREATE TRIGGER folio_entries_check BEFORE INSERT ON hotel.folio_entries FOR EACH ROW EXECUTE FUNCTION hotel.check_folio_entry();

-- Folio silinmez; kapalı folio değişmez; kimlik ve açılış alanları sabit.
CREATE FUNCTION hotel.guard_folios() RETURNS trigger AS $$
BEGIN
    IF TG_OP = 'DELETE' THEN
        RAISE EXCEPTION 'hotel.folios: DELETE yasak';
    END IF;
    IF OLD.status = 'Closed' THEN
        RAISE EXCEPTION 'hotel.folios: kapalı folio değiştirilemez';
    END IF;
    IF NEW.currency <> OLD.currency OR NEW.opened_by <> OLD.opened_by OR NEW.opened_at <> OLD.opened_at THEN
        RAISE EXCEPTION 'hotel.folios: açılış alanları değişmez';
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;
CREATE TRIGGER folios_guard BEFORE UPDATE OR DELETE ON hotel.folios FOR EACH ROW EXECUTE FUNCTION hotel.guard_folios();

-- Bakiye eşitliği: işlem sonunda folio toplamları kalem toplamlarına eşit olmalı.
CREATE FUNCTION hotel.check_folio_totals() RETURNS trigger AS $$
DECLARE
    fid uuid;
    tid uuid;
    d numeric;
    c numeric;
BEGIN
    IF TG_TABLE_NAME = 'folios' THEN
        tid := NEW.tenant_id; fid := NEW.id;
    ELSE
        tid := NEW.tenant_id; fid := NEW.folio_id;
    END IF;
    SELECT COALESCE(SUM(amount) FILTER (WHERE direction = 'Debit'), 0), COALESCE(SUM(amount) FILTER (WHERE direction = 'Credit'), 0)
      INTO d, c FROM hotel.folio_entries WHERE tenant_id = tid AND folio_id = fid;
    IF NOT EXISTS (SELECT 1 FROM hotel.folios WHERE tenant_id = tid AND id = fid AND debit_total = d AND credit_total = c) THEN
        RAISE EXCEPTION 'hotel.folios: toplamlar kalemlerle uyuşmuyor';
    END IF;
    RETURN NULL;
END;
$$ LANGUAGE plpgsql;
CREATE CONSTRAINT TRIGGER folios_totals AFTER INSERT OR UPDATE ON hotel.folios DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION hotel.check_folio_totals();
CREATE CONSTRAINT TRIGGER folio_entries_totals AFTER INSERT ON hotel.folio_entries DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION hotel.check_folio_totals();

-- Ters kayıt talebi ve vergi önerisi: silinmez, sonuçlanan değişmez, talep alanları sabit.
CREATE FUNCTION hotel.guard_decisions() RETURNS trigger AS $$
BEGIN
    IF TG_OP = 'DELETE' THEN
        RAISE EXCEPTION '%: DELETE yasak', TG_TABLE_NAME;
    END IF;
    IF OLD.status <> 'Pending' THEN
        RAISE EXCEPTION '%: sonuçlanmış karar değiştirilemez', TG_TABLE_NAME;
    END IF;
    IF NEW.id <> OLD.id OR NEW.tenant_id <> OLD.tenant_id THEN
        RAISE EXCEPTION '%: kimlik değişmez', TG_TABLE_NAME;
    END IF;
    -- Bekleyen kararda da talep alanları (talep eden, tutar/oran, kalem, not, talep denetimi) sabittir; yalnız karar alanları ve durum değişir.
    IF TG_TABLE_NAME = 'folio_reversals' THEN
        IF NEW.folio_id <> OLD.folio_id OR NEW.entry_id <> OLD.entry_id OR NEW.note <> OLD.note OR NEW.requested_by <> OLD.requested_by OR NEW.requested_at <> OLD.requested_at
           OR NEW.request_terminal <> OLD.request_terminal OR NEW.request_reason_code <> OLD.request_reason_code OR NEW.request_correlation_id <> OLD.request_correlation_id THEN
            RAISE EXCEPTION '%: talep alanları değiştirilemez', TG_TABLE_NAME;
        END IF;
    ELSIF TG_TABLE_NAME = 'tax_rate_proposals' THEN
        IF NEW.rate_percent <> OLD.rate_percent OR NEW.proposed_by <> OLD.proposed_by OR NEW.proposed_at <> OLD.proposed_at
           OR NEW.propose_terminal <> OLD.propose_terminal OR NEW.propose_reason_code <> OLD.propose_reason_code OR NEW.propose_correlation_id <> OLD.propose_correlation_id THEN
            RAISE EXCEPTION '%: öneri alanları değiştirilemez', TG_TABLE_NAME;
        END IF;
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;
CREATE TRIGGER folio_reversals_guard BEFORE UPDATE OR DELETE ON hotel.folio_reversals FOR EACH ROW EXECUTE FUNCTION hotel.guard_decisions();
CREATE TRIGGER tax_rate_proposals_guard BEFORE UPDATE OR DELETE ON hotel.tax_rate_proposals FOR EACH ROW EXECUTE FUNCTION hotel.guard_decisions();
");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
DROP TRIGGER IF EXISTS folio_entries_totals ON hotel.folio_entries;
DROP TRIGGER IF EXISTS folios_totals ON hotel.folios;
DROP FUNCTION IF EXISTS hotel.check_folio_totals();
DROP TRIGGER IF EXISTS folio_entries_check ON hotel.folio_entries;
DROP TRIGGER IF EXISTS folio_entries_immutable ON hotel.folio_entries;
DROP FUNCTION IF EXISTS hotel.check_folio_entry();
DROP TRIGGER IF EXISTS folios_guard ON hotel.folios;
DROP FUNCTION IF EXISTS hotel.guard_folios();
DROP TRIGGER IF EXISTS folio_reversals_guard ON hotel.folio_reversals;
DROP TRIGGER IF EXISTS tax_rate_proposals_guard ON hotel.tax_rate_proposals;
DROP FUNCTION IF EXISTS hotel.guard_decisions();");

            migrationBuilder.DropTable(
                name: "folio_reversals",
                schema: "hotel");

            migrationBuilder.DropTable(
                name: "folio_entries",
                schema: "hotel");

            migrationBuilder.DropTable(
                name: "tax_rate_proposals",
                schema: "hotel");

            migrationBuilder.DropTable(
                name: "folios",
                schema: "hotel");
        }
    }
}
