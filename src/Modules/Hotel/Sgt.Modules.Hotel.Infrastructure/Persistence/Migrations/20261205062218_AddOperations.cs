using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sgt.Modules.Hotel.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddOperations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "maintenance_requests",
                schema: "hotel",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    room_id = table.Column<Guid>(type: "uuid", nullable: true),
                    area_label = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    priority = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    out_of_order = table.Column<bool>(type: "boolean", nullable: false),
                    status = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    resolved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    touch = table.Column<int>(type: "integer", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_maintenance_requests", x => new { x.tenant_id, x.id });
                    table.ForeignKey(
                        name: "fk_maintenance_requests_rooms_tenant_id_room_id",
                        columns: x => new { x.tenant_id, x.room_id },
                        principalSchema: "hotel",
                        principalTable: "rooms",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "service_resources",
                schema: "hotel",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    kind = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    currency = table.Column<string>(type: "char(3)", nullable: false),
                    hourly_rate = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    tax_rate_percent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_service_resources", x => new { x.tenant_id, x.id });
                });

            migrationBuilder.CreateTable(
                name: "service_bookings",
                schema: "hotel",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    resource_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    start_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    end_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    reservation_id = table.Column<Guid>(type: "uuid", nullable: true),
                    currency = table.Column<string>(type: "char(3)", nullable: false),
                    price = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    tax_rate_percent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    status = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false),
                    touch = table.Column<int>(type: "integer", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_service_bookings", x => new { x.tenant_id, x.id });
                    table.ForeignKey(
                        name: "fk_service_bookings_service_resources_tenant_id_resource_id",
                        columns: x => new { x.tenant_id, x.resource_id },
                        principalSchema: "hotel",
                        principalTable: "service_resources",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_maintenance_requests_tenant_id_created_at_id",
                schema: "hotel",
                table: "maintenance_requests",
                columns: new[] { "tenant_id", "created_at", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_maintenance_requests_tenant_id_room_id",
                schema: "hotel",
                table: "maintenance_requests",
                columns: new[] { "tenant_id", "room_id" },
                filter: "room_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_service_bookings_tenant_id_resource_id_start_at",
                schema: "hotel",
                table: "service_bookings",
                columns: new[] { "tenant_id", "resource_id", "start_at" });

            migrationBuilder.CreateIndex(
                name: "ix_service_bookings_tenant_id_start_at_id",
                schema: "hotel",
                table: "service_bookings",
                columns: new[] { "tenant_id", "start_at", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_service_resources_tenant_id_code",
                schema: "hotel",
                table: "service_resources",
                columns: new[] { "tenant_id", "code" },
                unique: true);

            migrationBuilder.Sql(@"
ALTER TABLE hotel.maintenance_requests
    ADD CONSTRAINT ck_maintenance_priority CHECK (priority IN ('Low','Normal','High','Urgent')),
    ADD CONSTRAINT ck_maintenance_status CHECK (status IN ('Open','InProgress','Resolved')),
    ADD CONSTRAINT ck_maintenance_target CHECK (room_id IS NOT NULL OR area_label IS NOT NULL),
    ADD CONSTRAINT ck_maintenance_out_of_order CHECK (NOT out_of_order OR room_id IS NOT NULL),
    ADD CONSTRAINT ck_maintenance_resolved CHECK ((status = 'Resolved') = (resolved_at IS NOT NULL));

ALTER TABLE hotel.service_resources
    ADD CONSTRAINT ck_service_resources_kind CHECK (kind IN ('Spa','MeetingRoom')),
    ADD CONSTRAINT ck_service_resources_currency CHECK (currency IN ('TRY','EUR','GBP','USD')),
    ADD CONSTRAINT ck_service_resources_rate CHECK (hourly_rate > 0),
    ADD CONSTRAINT ck_service_resources_tax CHECK (tax_rate_percent >= 0 AND tax_rate_percent <= 100);
CREATE TRIGGER service_resources_immutable BEFORE UPDATE OR DELETE ON hotel.service_resources FOR EACH ROW EXECUTE FUNCTION hotel.forbid_change();

ALTER TABLE hotel.service_bookings
    ADD CONSTRAINT ck_service_bookings_kind CHECK (kind IN ('Spa','MeetingRoom')),
    ADD CONSTRAINT ck_service_bookings_currency CHECK (currency IN ('TRY','EUR','GBP','USD')),
    ADD CONSTRAINT ck_service_bookings_price CHECK (price > 0),
    ADD CONSTRAINT ck_service_bookings_status CHECK (status IN ('Booked','Completed','Cancelled','NoShow')),
    ADD CONSTRAINT ck_service_bookings_time CHECK (end_at > start_at AND end_at - start_at <= interval '12 hours');

-- Aynı kaynakta çakışan Booked/Completed rezervasyon olamaz (uygulama kilidinin yanında DB güvencesi).
CREATE EXTENSION IF NOT EXISTS btree_gist;
ALTER TABLE hotel.service_bookings ADD CONSTRAINT ex_service_bookings_no_overlap
    EXCLUDE USING gist (tenant_id WITH =, resource_id WITH =, tstzrange(start_at, end_at) WITH &&) WHERE (status IN ('Booked','Completed'));

-- Rezervasyon silinmez; sonuçlanan değişmez; zaman, fiyat, kaynak, bağlantı sabit.
CREATE FUNCTION hotel.guard_service_bookings() RETURNS trigger AS $$
BEGIN
    IF TG_OP = 'DELETE' THEN
        RAISE EXCEPTION 'hotel.service_bookings: DELETE yasak';
    END IF;
    IF OLD.status <> 'Booked' THEN
        RAISE EXCEPTION 'hotel.service_bookings: sonuçlanmış rezervasyon değiştirilemez';
    END IF;
    IF NEW.resource_id <> OLD.resource_id OR NEW.start_at <> OLD.start_at OR NEW.end_at <> OLD.end_at OR NEW.price <> OLD.price OR NEW.currency <> OLD.currency
       OR NEW.reservation_id IS DISTINCT FROM OLD.reservation_id THEN
        RAISE EXCEPTION 'hotel.service_bookings: rezervasyon alanları değişmez';
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;
CREATE TRIGGER service_bookings_guard BEFORE UPDATE OR DELETE ON hotel.service_bookings FOR EACH ROW EXECUTE FUNCTION hotel.guard_service_bookings();

-- Bakım talebi silinmez; çözülmüş talep değişmez; oda ve OutOfOrder bayrağı sabit.
CREATE FUNCTION hotel.guard_maintenance() RETURNS trigger AS $$
BEGIN
    IF TG_OP = 'DELETE' THEN
        RAISE EXCEPTION 'hotel.maintenance_requests: DELETE yasak';
    END IF;
    IF OLD.status = 'Resolved' THEN
        RAISE EXCEPTION 'hotel.maintenance_requests: çözülmüş talep değiştirilemez';
    END IF;
    IF NEW.room_id IS DISTINCT FROM OLD.room_id OR NEW.out_of_order <> OLD.out_of_order OR NEW.description <> OLD.description OR NEW.priority <> OLD.priority THEN
        RAISE EXCEPTION 'hotel.maintenance_requests: talep alanları değişmez';
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;
CREATE TRIGGER maintenance_guard BEFORE UPDATE OR DELETE ON hotel.maintenance_requests FOR EACH ROW EXECUTE FUNCTION hotel.guard_maintenance();
");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
DROP TRIGGER IF EXISTS maintenance_guard ON hotel.maintenance_requests;
DROP FUNCTION IF EXISTS hotel.guard_maintenance();
DROP TRIGGER IF EXISTS service_bookings_guard ON hotel.service_bookings;
DROP FUNCTION IF EXISTS hotel.guard_service_bookings();
DROP TRIGGER IF EXISTS service_resources_immutable ON hotel.service_resources;");

            migrationBuilder.DropTable(
                name: "maintenance_requests",
                schema: "hotel");

            migrationBuilder.DropTable(
                name: "service_bookings",
                schema: "hotel");

            migrationBuilder.DropTable(
                name: "service_resources",
                schema: "hotel");
        }
    }
}
