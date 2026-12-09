using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sgt.Modules.Hotel.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialHotel : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "hotel");

            migrationBuilder.CreateTable(
                name: "guests",
                schema: "hotel",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    first_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    last_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    nationality = table.Column<string>(type: "char(2)", nullable: false),
                    birth_date = table.Column<DateOnly>(type: "date", nullable: true),
                    document_type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    document_cipher = table.Column<string>(type: "text", nullable: false),
                    document_index = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    phone_cipher = table.Column<string>(type: "text", nullable: true),
                    player_id = table.Column<Guid>(type: "uuid", nullable: true),
                    touch = table.Column<int>(type: "integer", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_guests", x => new { x.tenant_id, x.id });
                });

            migrationBuilder.CreateTable(
                name: "inbox_messages",
                schema: "hotel",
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
                name: "outbox_messages",
                schema: "hotel",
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

            migrationBuilder.CreateTable(
                name: "room_types",
                schema: "hotel",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    max_occupancy = table.Column<int>(type: "integer", nullable: false),
                    currency = table.Column<string>(type: "char(3)", nullable: false),
                    nightly_rate = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    tax_rate_percent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_room_types", x => new { x.tenant_id, x.id });
                });

            migrationBuilder.CreateTable(
                name: "rooms",
                schema: "hotel",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    floor = table.Column<int>(type: "integer", nullable: false),
                    room_type_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    status_by = table.Column<Guid>(type: "uuid", nullable: true),
                    touch = table.Column<int>(type: "integer", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_rooms", x => new { x.tenant_id, x.id });
                    table.ForeignKey(
                        name: "fk_rooms_room_types_tenant_id_room_type_id",
                        columns: x => new { x.tenant_id, x.room_type_id },
                        principalSchema: "hotel",
                        principalTable: "room_types",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "reservations",
                schema: "hotel",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    room_type_id = table.Column<Guid>(type: "uuid", nullable: false),
                    arrival = table.Column<DateOnly>(type: "date", nullable: false),
                    departure = table.Column<DateOnly>(type: "date", nullable: false),
                    adults = table.Column<int>(type: "integer", nullable: false),
                    currency = table.Column<string>(type: "char(3)", nullable: false),
                    nightly_rate = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    tax_rate_percent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    source = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    status = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    requested_by = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    create_terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    create_reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    create_correlation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    guest_id = table.Column<Guid>(type: "uuid", nullable: true),
                    player_id = table.Column<Guid>(type: "uuid", nullable: true),
                    room_id = table.Column<Guid>(type: "uuid", nullable: true),
                    decision_status = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    decided_by = table.Column<Guid>(type: "uuid", nullable: true),
                    decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    decision_terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    decision_reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    decision_correlation_id = table.Column<Guid>(type: "uuid", nullable: true),
                    checked_in_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    checked_out_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    touch = table.Column<int>(type: "integer", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_reservations", x => new { x.tenant_id, x.id });
                    table.ForeignKey(
                        name: "fk_reservations_guests_tenant_id_guest_id",
                        columns: x => new { x.tenant_id, x.guest_id },
                        principalSchema: "hotel",
                        principalTable: "guests",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_reservations_room_types_tenant_id_room_type_id",
                        columns: x => new { x.tenant_id, x.room_type_id },
                        principalSchema: "hotel",
                        principalTable: "room_types",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_reservations_rooms_tenant_id_room_id",
                        columns: x => new { x.tenant_id, x.room_id },
                        principalSchema: "hotel",
                        principalTable: "rooms",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_guests_tenant_id_document_index",
                schema: "hotel",
                table: "guests",
                columns: new[] { "tenant_id", "document_index" },
                unique: true);

            // Ad/soyad ÖNEK araması: lower(kolon) LIKE 'x%' için text_pattern_ops (ILike btree'yi kullanamaz; her locale'de önek indeksi çalışır).
            migrationBuilder.Sql("CREATE INDEX ix_guests_last_name_prefix ON hotel.guests (tenant_id, lower(last_name) text_pattern_ops, first_name, id);");
            migrationBuilder.Sql("CREATE INDEX ix_guests_first_name_prefix ON hotel.guests (tenant_id, lower(first_name) text_pattern_ops);");

            migrationBuilder.CreateIndex(
                name: "ix_guests_tenant_id_last_name",
                schema: "hotel",
                table: "guests",
                columns: new[] { "tenant_id", "last_name" });

            migrationBuilder.CreateIndex(
                name: "ux_guests_player",
                schema: "hotel",
                table: "guests",
                columns: new[] { "tenant_id", "player_id" },
                unique: true,
                filter: "player_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_outbox_messages_next_attempt_at",
                schema: "hotel",
                table: "outbox_messages",
                column: "next_attempt_at",
                filter: "processed_at IS NULL AND dead_lettered = false");

            migrationBuilder.CreateIndex(
                name: "ix_outbox_messages_tenant_id_dead_lettered",
                schema: "hotel",
                table: "outbox_messages",
                columns: new[] { "tenant_id", "dead_lettered" });

            migrationBuilder.CreateIndex(
                name: "ix_reservations_tenant_id_created_at_id",
                schema: "hotel",
                table: "reservations",
                columns: new[] { "tenant_id", "created_at", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_reservations_tenant_id_guest_id",
                schema: "hotel",
                table: "reservations",
                columns: new[] { "tenant_id", "guest_id" });

            migrationBuilder.CreateIndex(
                name: "ix_reservations_tenant_id_room_type_id_status_arrival",
                schema: "hotel",
                table: "reservations",
                columns: new[] { "tenant_id", "room_type_id", "status", "arrival" });

            migrationBuilder.CreateIndex(
                name: "ux_reservations_one_checked_in_per_room",
                schema: "hotel",
                table: "reservations",
                columns: new[] { "tenant_id", "room_id" },
                unique: true,
                filter: "status = 'CheckedIn'");

            migrationBuilder.CreateIndex(
                name: "ix_room_types_tenant_id_code",
                schema: "hotel",
                table: "room_types",
                columns: new[] { "tenant_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_rooms_tenant_id_number",
                schema: "hotel",
                table: "rooms",
                columns: new[] { "tenant_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_rooms_tenant_id_room_type_id",
                schema: "hotel",
                table: "rooms",
                columns: new[] { "tenant_id", "room_type_id" });

            // Kısıtlar ve tetikleyiciler (Spec 041): para birimi/durum listeleri, tarih ve karar kuralları, durum geçişleri, değişmez alanlar.
            migrationBuilder.Sql(@"
ALTER TABLE hotel.room_types
    ADD CONSTRAINT ck_room_types_currency CHECK (currency IN ('TRY','EUR','GBP','USD')),
    ADD CONSTRAINT ck_room_types_rate CHECK (nightly_rate > 0),
    ADD CONSTRAINT ck_room_types_tax CHECK (tax_rate_percent >= 0 AND tax_rate_percent <= 100),
    ADD CONSTRAINT ck_room_types_occupancy CHECK (max_occupancy BETWEEN 1 AND 10);

ALTER TABLE hotel.rooms ADD CONSTRAINT ck_rooms_status CHECK (status IN ('Dirty','Cleaning','Clean','Inspected','OutOfOrder'));

ALTER TABLE hotel.guests ADD CONSTRAINT ck_guests_document_type CHECK (document_type IN ('Passport','NationalId','DriverLicense','Other'));

ALTER TABLE hotel.reservations
    ADD CONSTRAINT ck_reservations_currency CHECK (currency IN ('TRY','EUR','GBP','USD')),
    ADD CONSTRAINT ck_reservations_rate CHECK (nightly_rate > 0),
    ADD CONSTRAINT ck_reservations_tax CHECK (tax_rate_percent >= 0 AND tax_rate_percent <= 100),
    ADD CONSTRAINT ck_reservations_source CHECK (source IN ('FrontDesk','CasinoHost','Marketing')),
    ADD CONSTRAINT ck_reservations_status CHECK (status IN ('Requested','Approved','Rejected','Cancelled','NoShow','CheckedIn','CheckedOut')),
    ADD CONSTRAINT ck_reservations_dates CHECK (departure > arrival AND departure - arrival <= 60),
    ADD CONSTRAINT ck_reservations_adults CHECK (adults BETWEEN 1 AND 10),
    ADD CONSTRAINT ck_reservations_player_source CHECK (source = 'FrontDesk' OR player_id IS NOT NULL),
    ADD CONSTRAINT ck_reservations_decision_source CHECK ((source = 'FrontDesk') = (decision_status IS NULL)),
    ADD CONSTRAINT ck_reservations_decision CHECK (
        decision_status IS NULL
        OR (decision_status = 'Pending' AND decided_by IS NULL AND decided_at IS NULL AND decision_terminal IS NULL AND decision_reason_code IS NULL AND decision_correlation_id IS NULL)
        OR (decision_status IN ('Approved','Rejected') AND decided_by IS NOT NULL AND decided_at IS NOT NULL AND decided_by <> requested_by
            AND decision_terminal IS NOT NULL AND decision_reason_code IS NOT NULL AND decision_correlation_id IS NOT NULL)),
    ADD CONSTRAINT ck_reservations_decision_flow CHECK (
        (status <> 'Requested' OR decision_status = 'Pending')
        AND (status <> 'Rejected' OR decision_status = 'Rejected')
        AND (decision_status IS DISTINCT FROM 'Approved' OR status IN ('Approved','CheckedIn','CheckedOut','NoShow','Cancelled'))),
    ADD CONSTRAINT ck_reservations_checkin CHECK (
        ((status IN ('CheckedIn','CheckedOut')) = (room_id IS NOT NULL AND checked_in_at IS NOT NULL AND guest_id IS NOT NULL))
        AND ((status = 'CheckedOut') = (checked_out_at IS NOT NULL)));

-- Oda tipi tanımı değişmez (yeni fiyat = yeni oda tipi); rezervasyonlar anlık görüntü taşır.
CREATE FUNCTION hotel.forbid_change() RETURNS trigger AS $$
BEGIN
    RAISE EXCEPTION '% değişmez: % yasak', TG_TABLE_NAME, TG_OP;
END;
$$ LANGUAGE plpgsql;
CREATE TRIGGER room_types_immutable BEFORE UPDATE OR DELETE ON hotel.room_types FOR EACH ROW EXECUTE FUNCTION hotel.forbid_change();

-- Rezervasyon silinmez; son durumdan çıkılmaz; geçişler yalnız izinli; anlık görüntü ve talep alanları değişmez; verilmiş karar değişmez.
CREATE FUNCTION hotel.guard_reservations() RETURNS trigger AS $$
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
CREATE TRIGGER reservations_guard BEFORE UPDATE OR DELETE ON hotel.reservations FOR EACH ROW EXECUTE FUNCTION hotel.guard_reservations();");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
DROP TRIGGER IF EXISTS reservations_guard ON hotel.reservations;
DROP FUNCTION IF EXISTS hotel.guard_reservations();
DROP TRIGGER IF EXISTS room_types_immutable ON hotel.room_types;
DROP FUNCTION IF EXISTS hotel.forbid_change();");

            migrationBuilder.DropTable(
                name: "inbox_messages",
                schema: "hotel");

            migrationBuilder.DropTable(
                name: "outbox_messages",
                schema: "hotel");

            migrationBuilder.DropTable(
                name: "reservations",
                schema: "hotel");

            migrationBuilder.DropTable(
                name: "guests",
                schema: "hotel");

            migrationBuilder.DropTable(
                name: "rooms",
                schema: "hotel");

            migrationBuilder.DropTable(
                name: "room_types",
                schema: "hotel");
        }
    }
}
