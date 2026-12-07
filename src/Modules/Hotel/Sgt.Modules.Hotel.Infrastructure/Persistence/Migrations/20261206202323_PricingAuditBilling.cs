using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sgt.Modules.Hotel.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PricingAuditBilling : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_folios_reservations_tenant_id_id",
                schema: "hotel",
                table: "folios");

            migrationBuilder.AddColumn<bool>(
                name: "active",
                schema: "hotel",
                table: "rooms",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "active",
                schema: "hotel",
                table: "room_types",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<int>(
                name: "touch",
                schema: "hotel",
                table: "room_types",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                schema: "hotel",
                table: "room_types",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u);

            migrationBuilder.AddColumn<Guid>(
                name: "rate_plan_id",
                schema: "hotel",
                table: "reservations",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "total_amount",
                schema: "hotel",
                table: "reservations",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "label",
                schema: "hotel",
                table: "folios",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "reservation_id",
                schema: "hotel",
                table: "folios",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<int>(
                name: "window",
                schema: "hotel",
                table: "folios",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            // Mevcut folioların konaklaması kendi kimlikleridir (ana folio = rezervasyon kimliği). Kapalı folio koruması bu tek güncelleme için kapatılır.
            migrationBuilder.Sql(@"
ALTER TABLE hotel.folios DISABLE TRIGGER folios_guard;
UPDATE hotel.folios SET reservation_id = id WHERE reservation_id = '00000000-0000-0000-0000-000000000000';
ALTER TABLE hotel.folios ENABLE TRIGGER folios_guard;");

            migrationBuilder.AddColumn<Guid>(
                name: "transferred_from_entry_id",
                schema: "hotel",
                table: "folio_entries",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "city_ledger_accounts",
                schema: "hotel",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    currency = table.Column<string>(type: "char(3)", nullable: false),
                    touch = table.Column<int>(type: "integer", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_city_ledger_accounts", x => new { x.tenant_id, x.id });
                });

            migrationBuilder.CreateTable(
                name: "invoice_counters",
                schema: "hotel",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    series = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    last_number = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_invoice_counters", x => new { x.tenant_id, x.series });
                });

            migrationBuilder.CreateTable(
                name: "invoices",
                schema: "hotel",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    series = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    sequence = table.Column<long>(type: "bigint", nullable: false),
                    folio_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reservation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    payment_entry_id = table.Column<Guid>(type: "uuid", nullable: true),
                    currency = table.Column<string>(type: "char(3)", nullable: false),
                    bill_to_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    bill_to_tax_no = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    business_date = table.Column<DateOnly>(type: "date", nullable: false),
                    issued_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    correlation_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_invoices", x => new { x.tenant_id, x.id });
                    table.ForeignKey(
                        name: "fk_invoices_folios_tenant_id_folio_id",
                        columns: x => new { x.tenant_id, x.folio_id },
                        principalSchema: "hotel",
                        principalTable: "folios",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "night_audits",
                schema: "hotel",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    business_date = table.Column<DateOnly>(type: "date", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    stays_processed = table.Column<int>(type: "integer", nullable: false),
                    nights_posted = table.Column<int>(type: "integer", nullable: false),
                    no_shows = table.Column<int>(type: "integer", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    correlation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_night_audits", x => new { x.tenant_id, x.business_date });
                });

            migrationBuilder.CreateTable(
                name: "rate_plans",
                schema: "hotel",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    room_type_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    currency = table.Column<string>(type: "char(3)", nullable: false),
                    base_rate = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    min_nights = table.Column<int>(type: "integer", nullable: false),
                    active = table.Column<bool>(type: "boolean", nullable: false),
                    touch = table.Column<int>(type: "integer", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_rate_plans", x => new { x.tenant_id, x.id });
                    table.ForeignKey(
                        name: "fk_rate_plans_room_types_tenant_id_room_type_id",
                        columns: x => new { x.tenant_id, x.room_type_id },
                        principalSchema: "hotel",
                        principalTable: "room_types",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "reservation_nights",
                schema: "hotel",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reservation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    night = table.Column<DateOnly>(type: "date", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_reservation_nights", x => new { x.tenant_id, x.reservation_id, x.night });
                    table.ForeignKey(
                        name: "fk_reservation_nights_reservations_tenant_id_reservation_id",
                        columns: x => new { x.tenant_id, x.reservation_id },
                        principalSchema: "hotel",
                        principalTable: "reservations",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "city_ledger_entries",
                schema: "hotel",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    direction = table.Column<string>(type: "character varying(6)", maxLength: 6, nullable: false),
                    kind = table.Column<string>(type: "character varying(14)", maxLength: 14, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    folio_id = table.Column<Guid>(type: "uuid", nullable: true),
                    method = table.Column<string>(type: "character varying(14)", maxLength: 14, nullable: true),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    correlation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_city_ledger_entries", x => new { x.tenant_id, x.id });
                    table.ForeignKey(
                        name: "fk_city_ledger_entries_city_ledger_accounts_tenant_id_account_",
                        columns: x => new { x.tenant_id, x.account_id },
                        principalSchema: "hotel",
                        principalTable: "city_ledger_accounts",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "invoice_lines",
                schema: "hotel",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    invoice_id = table.Column<Guid>(type: "uuid", nullable: false),
                    no = table.Column<int>(type: "integer", nullable: false),
                    kind = table.Column<string>(type: "character varying(14)", maxLength: 14, nullable: false),
                    description = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    quantity = table.Column<int>(type: "integer", nullable: false),
                    gross = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    tax_rate_percent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    tax = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_invoice_lines", x => new { x.tenant_id, x.invoice_id, x.no });
                    table.ForeignKey(
                        name: "fk_invoice_lines_invoices_tenant_id_invoice_id",
                        columns: x => new { x.tenant_id, x.invoice_id },
                        principalSchema: "hotel",
                        principalTable: "invoices",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "rate_seasons",
                schema: "hotel",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    rate_plan_id = table.Column<Guid>(type: "uuid", nullable: false),
                    from = table.Column<DateOnly>(type: "date", nullable: false),
                    to = table.Column<DateOnly>(type: "date", nullable: false),
                    rate = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    min_nights = table.Column<int>(type: "integer", nullable: false),
                    closed_to_arrival = table.Column<bool>(type: "boolean", nullable: false),
                    closed_to_departure = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_rate_seasons", x => new { x.tenant_id, x.id });
                    table.ForeignKey(
                        name: "fk_rate_seasons_rate_plans_tenant_id_rate_plan_id",
                        columns: x => new { x.tenant_id, x.rate_plan_id },
                        principalSchema: "hotel",
                        principalTable: "rate_plans",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ux_folios_reservation_window",
                schema: "hotel",
                table: "folios",
                columns: new[] { "tenant_id", "reservation_id", "window" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_folio_entries_transfer_once",
                schema: "hotel",
                table: "folio_entries",
                columns: new[] { "tenant_id", "transferred_from_entry_id" },
                unique: true,
                filter: "transferred_from_entry_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_city_ledger_accounts_tenant_id_code",
                schema: "hotel",
                table: "city_ledger_accounts",
                columns: new[] { "tenant_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_city_ledger_entries_tenant_id_account_id_at",
                schema: "hotel",
                table: "city_ledger_entries",
                columns: new[] { "tenant_id", "account_id", "at" });

            migrationBuilder.CreateIndex(
                name: "ix_city_ledger_entries_tenant_id_folio_id",
                schema: "hotel",
                table: "city_ledger_entries",
                columns: new[] { "tenant_id", "folio_id" },
                filter: "folio_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_invoices_tenant_id_folio_id_issued_at",
                schema: "hotel",
                table: "invoices",
                columns: new[] { "tenant_id", "folio_id", "issued_at" });

            migrationBuilder.CreateIndex(
                name: "ix_invoices_tenant_id_issued_at_id",
                schema: "hotel",
                table: "invoices",
                columns: new[] { "tenant_id", "issued_at", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_invoices_tenant_id_series_sequence",
                schema: "hotel",
                table: "invoices",
                columns: new[] { "tenant_id", "series", "sequence" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_invoices_one_per_folio",
                schema: "hotel",
                table: "invoices",
                columns: new[] { "tenant_id", "folio_id" },
                unique: true,
                filter: "kind = 'Invoice'");

            migrationBuilder.CreateIndex(
                name: "ux_invoices_one_per_payment",
                schema: "hotel",
                table: "invoices",
                columns: new[] { "tenant_id", "payment_entry_id" },
                unique: true,
                filter: "payment_entry_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_rate_plans_tenant_id_code",
                schema: "hotel",
                table: "rate_plans",
                columns: new[] { "tenant_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_rate_plans_tenant_id_room_type_id",
                schema: "hotel",
                table: "rate_plans",
                columns: new[] { "tenant_id", "room_type_id" });

            migrationBuilder.CreateIndex(
                name: "ix_rate_seasons_tenant_id_rate_plan_id",
                schema: "hotel",
                table: "rate_seasons",
                columns: new[] { "tenant_id", "rate_plan_id" });

            migrationBuilder.AddForeignKey(
                name: "fk_folios_reservations_tenant_id_reservation_id",
                schema: "hotel",
                table: "folios",
                columns: new[] { "tenant_id", "reservation_id" },
                principalSchema: "hotel",
                principalTable: "reservations",
                principalColumns: new[] { "tenant_id", "id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.Sql(@"
-- Oda tipi: kod/para birimi/fiyat/vergi değişmez (fiyat değişikliği fiyat planıyla); yalnız ad, azami kişi, aktiflik ve sürüm sayacı. Silinmez.
DROP TRIGGER room_types_immutable ON hotel.room_types;
CREATE FUNCTION hotel.guard_room_types() RETURNS trigger AS $$
BEGIN
    IF TG_OP = 'DELETE' THEN
        RAISE EXCEPTION 'hotel.room_types: DELETE yasak';
    END IF;
    IF NEW.tenant_id <> OLD.tenant_id OR NEW.id <> OLD.id OR NEW.code <> OLD.code OR NEW.currency <> OLD.currency OR NEW.nightly_rate <> OLD.nightly_rate
       OR NEW.tax_rate_percent <> OLD.tax_rate_percent THEN
        RAISE EXCEPTION 'hotel.room_types: kod, para birimi, fiyat ve vergi değişmez';
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;
CREATE TRIGGER room_types_guard BEFORE UPDATE OR DELETE ON hotel.room_types FOR EACH ROW EXECUTE FUNCTION hotel.guard_room_types();

-- Rezervasyon: fiyat planı ve toplam da anlık görüntüdür (değişmez).
CREATE OR REPLACE FUNCTION hotel.guard_reservations() RETURNS trigger AS $$
BEGIN
    IF TG_OP = 'DELETE' THEN
        RAISE EXCEPTION 'hotel.reservations: DELETE yasak';
    END IF;
    IF OLD.status IN ('Rejected','Cancelled','NoShow','CheckedOut') THEN
        RAISE EXCEPTION 'hotel.reservations: sonuçlanmış rezervasyon değiştirilemez';
    END IF;
    IF NEW.tenant_id <> OLD.tenant_id OR NEW.id <> OLD.id OR NEW.room_type_id <> OLD.room_type_id OR NEW.arrival <> OLD.arrival OR NEW.departure <> OLD.departure
       OR NEW.adults <> OLD.adults OR NEW.currency <> OLD.currency OR NEW.nightly_rate <> OLD.nightly_rate OR NEW.tax_rate_percent <> OLD.tax_rate_percent
       OR NEW.total_amount <> OLD.total_amount OR NEW.rate_plan_id IS DISTINCT FROM OLD.rate_plan_id
       OR NEW.source <> OLD.source OR NEW.requested_by <> OLD.requested_by OR NEW.created_at <> OLD.created_at OR NEW.create_terminal <> OLD.create_terminal
       OR NEW.create_reason_code <> OLD.create_reason_code OR NEW.create_correlation_id <> OLD.create_correlation_id THEN
        RAISE EXCEPTION 'hotel.reservations: değişmez alanlar güncellenemez';
    END IF;
    IF NEW.status <> OLD.status AND NOT (
        (OLD.status = 'Requested' AND NEW.status IN ('Approved','Rejected','Cancelled'))
        OR (OLD.status = 'Approved' AND NEW.status IN ('Cancelled','NoShow','CheckedIn'))
        OR (OLD.status = 'CheckedIn' AND NEW.status = 'CheckedOut')) THEN
        RAISE EXCEPTION 'hotel.reservations: % -> % geçişi yasak', OLD.status, NEW.status;
    END IF;
    IF OLD.decision_status IN ('Approved','Rejected') AND (NEW.decision_status IS DISTINCT FROM OLD.decision_status OR NEW.decided_by IS DISTINCT FROM OLD.decided_by
       OR NEW.decided_at IS DISTINCT FROM OLD.decided_at) THEN
        RAISE EXCEPTION 'hotel.reservations: verilmiş karar değiştirilemez';
    END IF;
    IF OLD.room_id IS NOT NULL AND NEW.room_id IS DISTINCT FROM OLD.room_id THEN
        RAISE EXCEPTION 'hotel.reservations: oda ataması değiştirilemez';
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;

ALTER TABLE hotel.reservations ADD CONSTRAINT ck_reservations_total CHECK (total_amount >= 0);

-- Folio: konaklama bağı ve pencere değişmez.
CREATE OR REPLACE FUNCTION hotel.guard_folios() RETURNS trigger AS $$
BEGIN
    IF TG_OP = 'DELETE' THEN
        RAISE EXCEPTION 'hotel.folios: DELETE yasak';
    END IF;
    IF OLD.status = 'Closed' THEN
        RAISE EXCEPTION 'hotel.folios: kapalı folio değiştirilemez';
    END IF;
    IF NEW.currency <> OLD.currency OR NEW.opened_by <> OLD.opened_by OR NEW.opened_at <> OLD.opened_at
       OR NEW.reservation_id <> OLD.reservation_id OR NEW.""window"" <> OLD.""window"" OR NEW.label IS DISTINCT FROM OLD.label THEN
        RAISE EXCEPTION 'hotel.folios: açılış alanları değişmez';
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;
ALTER TABLE hotel.folios ADD CONSTRAINT ck_folios_window CHECK (""window"" BETWEEN 1 AND 4 AND (""window"" = 1) = (label IS NULL) AND (""window"" > 1 OR reservation_id = id));

-- Kalem türleri: CityLedger eklendi; aktarımla gelen kalem kaynak kalemle (başka folio, borç, aynı tür/tutar/vergi, satış kaynaklı olmayan) uyumlu olmalı.
ALTER TABLE hotel.folio_entries DROP CONSTRAINT ck_folio_entries_kind;
ALTER TABLE hotel.folio_entries ADD CONSTRAINT ck_folio_entries_kind CHECK (kind IN ('RoomCharge','FoodBeverage','Spa','MeetingRoom','Laundry','Other','Cash','Card','BankTransfer','Comp','CityLedger'));
ALTER TABLE hotel.folio_entries ADD CONSTRAINT ck_folio_entries_transfer CHECK (transferred_from_entry_id IS NULL OR (direction = 'Debit' AND reverses_entry_id IS NULL AND source_id IS NULL AND kind IN ('RoomCharge','FoodBeverage','Spa','MeetingRoom','Laundry','Other')));
ALTER TABLE hotel.folio_entries ADD CONSTRAINT ck_folio_entries_city_ledger CHECK (kind <> 'CityLedger' OR (direction = 'Credit' AND is_deposit = false AND reverses_entry_id IS NULL AND player_id IS NULL));

CREATE OR REPLACE FUNCTION hotel.check_folio_entry() RETURNS trigger AS $$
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
    IF NEW.transferred_from_entry_id IS NOT NULL THEN
        SELECT * INTO orig FROM hotel.folio_entries WHERE tenant_id = NEW.tenant_id AND id = NEW.transferred_from_entry_id;
        IF NOT FOUND OR orig.folio_id = NEW.folio_id OR orig.direction <> 'Debit' OR orig.reverses_entry_id IS NOT NULL OR orig.source_id IS NOT NULL
           OR orig.amount <> NEW.amount OR orig.kind <> NEW.kind OR orig.tax_rate_percent <> NEW.tax_rate_percent THEN
            RAISE EXCEPTION 'hotel.folio_entries: geçersiz aktarım';
        END IF;
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;

CREATE EXTENSION IF NOT EXISTS btree_gist;

-- Fiyat planı ve cari hesap: silinmez, tanım alanları değişmez (yalnız aktiflik/sürüm sayacı); sezon, gece fiyatı, gece denetimi, fatura, cari satırı append-only.
CREATE FUNCTION hotel.guard_rate_plans() RETURNS trigger AS $$
BEGIN
    IF TG_OP = 'DELETE' THEN
        RAISE EXCEPTION '%: DELETE yasak', TG_TABLE_NAME;
    END IF;
    IF TG_TABLE_NAME = 'rate_plans' THEN
        IF NEW.tenant_id <> OLD.tenant_id OR NEW.id <> OLD.id OR NEW.room_type_id <> OLD.room_type_id OR NEW.code <> OLD.code OR NEW.name <> OLD.name
           OR NEW.currency <> OLD.currency OR NEW.base_rate <> OLD.base_rate OR NEW.min_nights <> OLD.min_nights THEN
            RAISE EXCEPTION 'hotel.rate_plans: tanım alanları değişmez';
        END IF;
    ELSIF TG_TABLE_NAME = 'city_ledger_accounts' THEN
        IF NEW.tenant_id <> OLD.tenant_id OR NEW.id <> OLD.id OR NEW.code <> OLD.code OR NEW.name <> OLD.name OR NEW.currency <> OLD.currency THEN
            RAISE EXCEPTION 'hotel.city_ledger_accounts: tanım alanları değişmez';
        END IF;
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;
CREATE TRIGGER rate_plans_guard BEFORE UPDATE OR DELETE ON hotel.rate_plans FOR EACH ROW EXECUTE FUNCTION hotel.guard_rate_plans();
CREATE TRIGGER city_ledger_accounts_guard BEFORE UPDATE OR DELETE ON hotel.city_ledger_accounts FOR EACH ROW EXECUTE FUNCTION hotel.guard_rate_plans();
CREATE TRIGGER rate_seasons_immutable BEFORE UPDATE OR DELETE ON hotel.rate_seasons FOR EACH ROW EXECUTE FUNCTION hotel.forbid_change();
CREATE TRIGGER reservation_nights_immutable BEFORE UPDATE OR DELETE ON hotel.reservation_nights FOR EACH ROW EXECUTE FUNCTION hotel.forbid_change();
CREATE TRIGGER night_audits_immutable BEFORE UPDATE OR DELETE ON hotel.night_audits FOR EACH ROW EXECUTE FUNCTION hotel.forbid_change();
CREATE TRIGGER invoices_immutable BEFORE UPDATE OR DELETE ON hotel.invoices FOR EACH ROW EXECUTE FUNCTION hotel.forbid_change();
CREATE TRIGGER invoice_lines_immutable BEFORE UPDATE OR DELETE ON hotel.invoice_lines FOR EACH ROW EXECUTE FUNCTION hotel.forbid_change();
CREATE TRIGGER city_ledger_entries_immutable BEFORE UPDATE OR DELETE ON hotel.city_ledger_entries FOR EACH ROW EXECUTE FUNCTION hotel.forbid_change();

ALTER TABLE hotel.rate_plans
    ADD CONSTRAINT ck_rate_plans_currency CHECK (currency IN ('TRY','EUR','GBP','USD')),
    ADD CONSTRAINT ck_rate_plans_rate CHECK (base_rate > 0),
    ADD CONSTRAINT ck_rate_plans_min_nights CHECK (min_nights BETWEEN 1 AND 60);
ALTER TABLE hotel.rate_seasons
    ADD CONSTRAINT ck_rate_seasons_range CHECK (""to"" > ""from""),
    ADD CONSTRAINT ck_rate_seasons_rate CHECK (rate > 0),
    ADD CONSTRAINT ck_rate_seasons_min_nights CHECK (min_nights BETWEEN 1 AND 60),
    ADD CONSTRAINT ex_rate_seasons_no_overlap EXCLUDE USING gist (tenant_id WITH =, rate_plan_id WITH =, daterange(""from"", ""to"", '[)') WITH &&);
ALTER TABLE hotel.reservation_nights ADD CONSTRAINT ck_reservation_nights_amount CHECK (amount > 0);
ALTER TABLE hotel.night_audits
    ADD CONSTRAINT ck_night_audits_counts CHECK (stays_processed >= 0 AND nights_posted >= 0 AND no_shows >= 0);
ALTER TABLE hotel.invoices
    ADD CONSTRAINT ck_invoices_kind CHECK (kind IN ('Invoice','Receipt')),
    ADD CONSTRAINT ck_invoices_currency CHECK (currency IN ('TRY','EUR','GBP','USD')),
    ADD CONSTRAINT ck_invoices_sequence CHECK (sequence > 0),
    ADD CONSTRAINT ck_invoices_payment CHECK ((kind = 'Receipt') = (payment_entry_id IS NOT NULL));
ALTER TABLE hotel.invoice_lines
    ADD CONSTRAINT ck_invoice_lines_amounts CHECK (gross <> 0 AND quantity >= 0 AND tax_rate_percent >= 0 AND tax_rate_percent <= 100);
ALTER TABLE hotel.city_ledger_accounts ADD CONSTRAINT ck_city_ledger_accounts_currency CHECK (currency IN ('TRY','EUR','GBP','USD'));
ALTER TABLE hotel.city_ledger_entries
    ADD CONSTRAINT ck_city_ledger_entries_direction CHECK (direction IN ('Debit','Credit')),
    ADD CONSTRAINT ck_city_ledger_entries_kind CHECK ((kind = 'FolioTransfer' AND direction = 'Debit' AND folio_id IS NOT NULL AND method IS NULL)
        OR (kind = 'Settlement' AND direction = 'Credit' AND folio_id IS NULL AND method IN ('Card','BankTransfer'))),
    ADD CONSTRAINT ck_city_ledger_entries_amount CHECK (amount > 0);

-- Cari hesap bakiyesi hiçbir işlem sonunda negatif olamaz (tahsilat bakiyeyi aşamaz).
CREATE FUNCTION hotel.check_city_ledger_balance() RETURNS trigger AS $$
DECLARE
    bal numeric;
BEGIN
    SELECT COALESCE(SUM(CASE WHEN direction = 'Debit' THEN amount ELSE -amount END), 0) INTO bal
      FROM hotel.city_ledger_entries WHERE tenant_id = NEW.tenant_id AND account_id = NEW.account_id;
    IF bal < 0 THEN
        RAISE EXCEPTION 'hotel.city_ledger_entries: bakiye negatif olamaz';
    END IF;
    RETURN NULL;
END;
$$ LANGUAGE plpgsql;
CREATE CONSTRAINT TRIGGER city_ledger_entries_balance AFTER INSERT ON hotel.city_ledger_entries DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION hotel.check_city_ledger_balance();

-- Boşluksuz fatura numarası: sayaç yalnız 1'den başlar ve +1 artar, silinmez; sayaçtaki son numaranın faturası işlem sonunda var olmalı; fatura numarası sayacı aşamaz.
CREATE FUNCTION hotel.guard_invoice_counters() RETURNS trigger AS $$
BEGIN
    IF TG_OP = 'DELETE' THEN
        RAISE EXCEPTION 'hotel.invoice_counters: DELETE yasak';
    END IF;
    IF TG_OP = 'INSERT' AND NEW.last_number <> 1 THEN
        RAISE EXCEPTION 'hotel.invoice_counters: sayaç 1 ile başlar';
    END IF;
    IF TG_OP = 'UPDATE' AND (NEW.last_number <> OLD.last_number + 1 OR NEW.tenant_id <> OLD.tenant_id OR NEW.series <> OLD.series) THEN
        RAISE EXCEPTION 'hotel.invoice_counters: sayaç yalnız +1 artar';
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;
CREATE TRIGGER invoice_counters_guard BEFORE INSERT OR UPDATE OR DELETE ON hotel.invoice_counters FOR EACH ROW EXECUTE FUNCTION hotel.guard_invoice_counters();

CREATE FUNCTION hotel.check_invoice_numbers() RETURNS trigger AS $$
BEGIN
    IF TG_TABLE_NAME = 'invoice_counters' THEN
        IF NOT EXISTS (SELECT 1 FROM hotel.invoices WHERE tenant_id = NEW.tenant_id AND series = NEW.series AND sequence = NEW.last_number) THEN
            RAISE EXCEPTION 'hotel.invoice_counters: % serisinde % numaralı belge yok (numara boşa çıkamaz)', NEW.series, NEW.last_number;
        END IF;
    ELSIF NOT EXISTS (SELECT 1 FROM hotel.invoice_counters WHERE tenant_id = NEW.tenant_id AND series = NEW.series AND last_number >= NEW.sequence) THEN
        RAISE EXCEPTION 'hotel.invoices: numara sayaçtan büyük olamaz';
    END IF;
    RETURN NULL;
END;
$$ LANGUAGE plpgsql;
CREATE CONSTRAINT TRIGGER invoice_counters_filled AFTER INSERT OR UPDATE ON hotel.invoice_counters DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION hotel.check_invoice_numbers();
CREATE CONSTRAINT TRIGGER invoices_within_counter AFTER INSERT ON hotel.invoices DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION hotel.check_invoice_numbers();
");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
ALTER TABLE hotel.folio_entries DROP CONSTRAINT ck_folio_entries_city_ledger;
ALTER TABLE hotel.folio_entries DROP CONSTRAINT ck_folio_entries_transfer;
ALTER TABLE hotel.folio_entries DROP CONSTRAINT ck_folio_entries_kind;
ALTER TABLE hotel.folio_entries ADD CONSTRAINT ck_folio_entries_kind CHECK (kind IN ('RoomCharge','FoodBeverage','Spa','MeetingRoom','Laundry','Other','Cash','Card','BankTransfer','Comp'));
ALTER TABLE hotel.folios DROP CONSTRAINT ck_folios_window;
ALTER TABLE hotel.reservations DROP CONSTRAINT ck_reservations_total;

CREATE OR REPLACE FUNCTION hotel.check_folio_entry() RETURNS trigger AS $$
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

CREATE OR REPLACE FUNCTION hotel.guard_folios() RETURNS trigger AS $$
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

CREATE OR REPLACE FUNCTION hotel.guard_reservations() RETURNS trigger AS $$
BEGIN
    IF TG_OP = 'DELETE' THEN
        RAISE EXCEPTION 'hotel.reservations: DELETE yasak';
    END IF;
    IF OLD.status IN ('Rejected','Cancelled','NoShow','CheckedOut') THEN
        RAISE EXCEPTION 'hotel.reservations: sonuçlanmış rezervasyon değiştirilemez';
    END IF;
    IF NEW.tenant_id <> OLD.tenant_id OR NEW.id <> OLD.id OR NEW.room_type_id <> OLD.room_type_id OR NEW.arrival <> OLD.arrival OR NEW.departure <> OLD.departure
       OR NEW.adults <> OLD.adults OR NEW.currency <> OLD.currency OR NEW.nightly_rate <> OLD.nightly_rate OR NEW.tax_rate_percent <> OLD.tax_rate_percent
       OR NEW.source <> OLD.source OR NEW.requested_by <> OLD.requested_by OR NEW.created_at <> OLD.created_at OR NEW.create_terminal <> OLD.create_terminal
       OR NEW.create_reason_code <> OLD.create_reason_code OR NEW.create_correlation_id <> OLD.create_correlation_id THEN
        RAISE EXCEPTION 'hotel.reservations: değişmez alanlar güncellenemez';
    END IF;
    IF NEW.status <> OLD.status AND NOT (
        (OLD.status = 'Requested' AND NEW.status IN ('Approved','Rejected','Cancelled'))
        OR (OLD.status = 'Approved' AND NEW.status IN ('Cancelled','NoShow','CheckedIn'))
        OR (OLD.status = 'CheckedIn' AND NEW.status = 'CheckedOut')) THEN
        RAISE EXCEPTION 'hotel.reservations: % -> % geçişi yasak', OLD.status, NEW.status;
    END IF;
    IF OLD.decision_status IN ('Approved','Rejected') AND (NEW.decision_status IS DISTINCT FROM OLD.decision_status OR NEW.decided_by IS DISTINCT FROM OLD.decided_by
       OR NEW.decided_at IS DISTINCT FROM OLD.decided_at) THEN
        RAISE EXCEPTION 'hotel.reservations: verilmiş karar değiştirilemez';
    END IF;
    IF OLD.room_id IS NOT NULL AND NEW.room_id IS DISTINCT FROM OLD.room_id THEN
        RAISE EXCEPTION 'hotel.reservations: oda ataması değiştirilemez';
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;

DROP TRIGGER room_types_guard ON hotel.room_types;
DROP FUNCTION hotel.guard_room_types();
CREATE TRIGGER room_types_immutable BEFORE UPDATE OR DELETE ON hotel.room_types FOR EACH ROW EXECUTE FUNCTION hotel.forbid_change();
");

            migrationBuilder.DropForeignKey(
                name: "fk_folios_reservations_tenant_id_reservation_id",
                schema: "hotel",
                table: "folios");

            migrationBuilder.DropTable(
                name: "city_ledger_entries",
                schema: "hotel");

            migrationBuilder.DropTable(
                name: "invoice_counters",
                schema: "hotel");

            migrationBuilder.DropTable(
                name: "invoice_lines",
                schema: "hotel");

            migrationBuilder.DropTable(
                name: "night_audits",
                schema: "hotel");

            migrationBuilder.DropTable(
                name: "rate_seasons",
                schema: "hotel");

            migrationBuilder.DropTable(
                name: "reservation_nights",
                schema: "hotel");

            migrationBuilder.DropTable(
                name: "city_ledger_accounts",
                schema: "hotel");

            migrationBuilder.DropTable(
                name: "invoices",
                schema: "hotel");

            migrationBuilder.DropTable(
                name: "rate_plans",
                schema: "hotel");

            migrationBuilder.DropIndex(
                name: "ux_folios_reservation_window",
                schema: "hotel",
                table: "folios");

            migrationBuilder.DropIndex(
                name: "ux_folio_entries_transfer_once",
                schema: "hotel",
                table: "folio_entries");

            migrationBuilder.DropColumn(
                name: "active",
                schema: "hotel",
                table: "rooms");

            migrationBuilder.DropColumn(
                name: "active",
                schema: "hotel",
                table: "room_types");

            migrationBuilder.DropColumn(
                name: "touch",
                schema: "hotel",
                table: "room_types");

            migrationBuilder.DropColumn(
                name: "xmin",
                schema: "hotel",
                table: "room_types");

            migrationBuilder.DropColumn(
                name: "rate_plan_id",
                schema: "hotel",
                table: "reservations");

            migrationBuilder.DropColumn(
                name: "total_amount",
                schema: "hotel",
                table: "reservations");

            migrationBuilder.DropColumn(
                name: "label",
                schema: "hotel",
                table: "folios");

            migrationBuilder.DropColumn(
                name: "reservation_id",
                schema: "hotel",
                table: "folios");

            migrationBuilder.DropColumn(
                name: "window",
                schema: "hotel",
                table: "folios");

            migrationBuilder.DropColumn(
                name: "transferred_from_entry_id",
                schema: "hotel",
                table: "folio_entries");

            migrationBuilder.Sql(@"
DROP FUNCTION IF EXISTS hotel.check_invoice_numbers();
DROP FUNCTION IF EXISTS hotel.guard_invoice_counters();
DROP FUNCTION IF EXISTS hotel.check_city_ledger_balance();
DROP FUNCTION IF EXISTS hotel.guard_rate_plans();");

            migrationBuilder.AddForeignKey(
                name: "fk_folios_reservations_tenant_id_id",
                schema: "hotel",
                table: "folios",
                columns: new[] { "tenant_id", "id" },
                principalSchema: "hotel",
                principalTable: "reservations",
                principalColumns: new[] { "tenant_id", "id" },
                onDelete: ReferentialAction.Restrict);
        }
    }
}
