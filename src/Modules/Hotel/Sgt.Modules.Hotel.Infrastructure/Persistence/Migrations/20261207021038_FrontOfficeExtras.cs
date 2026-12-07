using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sgt.Modules.Hotel.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FrontOfficeExtras : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_folios_reservations_tenant_id_reservation_id",
                schema: "hotel",
                table: "folios");

            migrationBuilder.CreateTable(
                name: "group_blocks",
                schema: "hotel",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    arrival = table.Column<DateOnly>(type: "date", nullable: false),
                    departure = table.Column<DateOnly>(type: "date", nullable: false),
                    cut_off_date = table.Column<DateOnly>(type: "date", nullable: false),
                    currency = table.Column<string>(type: "char(3)", nullable: false),
                    status = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    touch = table.Column<int>(type: "integer", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_group_blocks", x => new { x.tenant_id, x.id });
                });

            migrationBuilder.CreateTable(
                name: "housekeeping_tasks",
                schema: "hotel",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    room_id = table.Column<Guid>(type: "uuid", nullable: false),
                    assigned_to = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    note = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    status = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    touch = table.Column<int>(type: "integer", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_housekeeping_tasks", x => new { x.tenant_id, x.id });
                    table.ForeignKey(
                        name: "fk_housekeeping_tasks_rooms_tenant_id_room_id",
                        columns: x => new { x.tenant_id, x.room_id },
                        principalSchema: "hotel",
                        principalTable: "rooms",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "reservation_guarantees",
                schema: "hotel",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reservation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    deposit_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    correlation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_reservation_guarantees", x => new { x.tenant_id, x.reservation_id });
                    table.ForeignKey(
                        name: "fk_reservation_guarantees_reservations_tenant_id_reservation_id",
                        columns: x => new { x.tenant_id, x.reservation_id },
                        principalSchema: "hotel",
                        principalTable: "reservations",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "reservation_links",
                schema: "hotel",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reservation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    related_id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    correlation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_reservation_links", x => new { x.tenant_id, x.reservation_id, x.kind });
                    table.ForeignKey(
                        name: "fk_reservation_links_reservations_tenant_id_reservation_id",
                        columns: x => new { x.tenant_id, x.reservation_id },
                        principalSchema: "hotel",
                        principalTable: "reservations",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "room_keys",
                schema: "hotel",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    reservation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    room_id = table.Column<Guid>(type: "uuid", nullable: false),
                    valid_from = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    valid_to = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    vendor_ref = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    status = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    issued_by = table.Column<Guid>(type: "uuid", nullable: false),
                    issued_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    cancelled_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    touch = table.Column<int>(type: "integer", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_room_keys", x => new { x.tenant_id, x.id });
                    table.ForeignKey(
                        name: "fk_room_keys_reservations_tenant_id_reservation_id",
                        columns: x => new { x.tenant_id, x.reservation_id },
                        principalSchema: "hotel",
                        principalTable: "reservations",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_room_keys_rooms_tenant_id_room_id",
                        columns: x => new { x.tenant_id, x.room_id },
                        principalSchema: "hotel",
                        principalTable: "rooms",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "stay_packages",
                schema: "hotel",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    room_type_id = table.Column<Guid>(type: "uuid", nullable: false),
                    currency = table.Column<string>(type: "char(3)", nullable: false),
                    room_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    active = table.Column<bool>(type: "boolean", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    touch = table.Column<int>(type: "integer", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_stay_packages", x => new { x.tenant_id, x.id });
                    table.ForeignKey(
                        name: "fk_stay_packages_room_types_tenant_id_room_type_id",
                        columns: x => new { x.tenant_id, x.room_type_id },
                        principalSchema: "hotel",
                        principalTable: "room_types",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "group_block_lines",
                schema: "hotel",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    block_id = table.Column<Guid>(type: "uuid", nullable: false),
                    room_type_id = table.Column<Guid>(type: "uuid", nullable: false),
                    rooms = table.Column<int>(type: "integer", nullable: false),
                    nightly_rate = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_group_block_lines", x => new { x.tenant_id, x.block_id, x.room_type_id });
                    table.ForeignKey(
                        name: "fk_group_block_lines_group_blocks_tenant_id_block_id",
                        columns: x => new { x.tenant_id, x.block_id },
                        principalSchema: "hotel",
                        principalTable: "group_blocks",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_group_block_lines_room_types_tenant_id_room_type_id",
                        columns: x => new { x.tenant_id, x.room_type_id },
                        principalSchema: "hotel",
                        principalTable: "room_types",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "stay_package_components",
                schema: "hotel",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    package_id = table.Column<Guid>(type: "uuid", nullable: false),
                    position = table.Column<int>(type: "integer", nullable: false),
                    kind = table.Column<string>(type: "character varying(14)", maxLength: 14, nullable: false),
                    description = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    amount_per_night = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    tax_rate_percent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_stay_package_components", x => new { x.tenant_id, x.package_id, x.position });
                    table.ForeignKey(
                        name: "fk_stay_package_components_stay_packages_tenant_id_package_id",
                        columns: x => new { x.tenant_id, x.package_id },
                        principalSchema: "hotel",
                        principalTable: "stay_packages",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_group_block_lines_tenant_id_room_type_id",
                schema: "hotel",
                table: "group_block_lines",
                columns: new[] { "tenant_id", "room_type_id" });

            migrationBuilder.CreateIndex(
                name: "ix_group_blocks_tenant_id_code",
                schema: "hotel",
                table: "group_blocks",
                columns: new[] { "tenant_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_housekeeping_tasks_tenant_id_assigned_to_status",
                schema: "hotel",
                table: "housekeeping_tasks",
                columns: new[] { "tenant_id", "assigned_to", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_housekeeping_tasks_tenant_id_created_at_id",
                schema: "hotel",
                table: "housekeeping_tasks",
                columns: new[] { "tenant_id", "created_at", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_housekeeping_tasks_tenant_id_room_id_status",
                schema: "hotel",
                table: "housekeeping_tasks",
                columns: new[] { "tenant_id", "room_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_reservation_links_tenant_id_kind_related_id",
                schema: "hotel",
                table: "reservation_links",
                columns: new[] { "tenant_id", "kind", "related_id" });

            migrationBuilder.CreateIndex(
                name: "ix_room_keys_tenant_id_reservation_id_status",
                schema: "hotel",
                table: "room_keys",
                columns: new[] { "tenant_id", "reservation_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_room_keys_tenant_id_room_id",
                schema: "hotel",
                table: "room_keys",
                columns: new[] { "tenant_id", "room_id" });

            migrationBuilder.CreateIndex(
                name: "ix_stay_packages_tenant_id_code",
                schema: "hotel",
                table: "stay_packages",
                columns: new[] { "tenant_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_stay_packages_tenant_id_room_type_id",
                schema: "hotel",
                table: "stay_packages",
                columns: new[] { "tenant_id", "room_type_id" });

            // Spec 068-074: değişmezlik/geçiş kuralları. Girişli konaklamada oda değişebilir (oda değişimi/upgrade, Spec 069); diğer durumlarda atama sabittir.
            migrationBuilder.Sql(@"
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
    IF OLD.room_id IS NOT NULL AND NEW.room_id IS DISTINCT FROM OLD.room_id AND NOT (OLD.status = 'CheckedIn' AND NEW.status = 'CheckedIn') THEN
        RAISE EXCEPTION 'hotel.reservations: oda ataması değiştirilemez';
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;

CREATE OR REPLACE FUNCTION hotel.guard_front_office() RETURNS trigger AS $$
BEGIN
    IF TG_OP = 'DELETE' THEN
        RAISE EXCEPTION '%: DELETE yasak', TG_TABLE_NAME;
    END IF;
    IF TG_TABLE_NAME = 'room_keys' THEN
        IF OLD.status = 'Cancelled' OR NEW.status NOT IN ('Active','Cancelled') OR NEW.tenant_id <> OLD.tenant_id OR NEW.id <> OLD.id OR NEW.reservation_id <> OLD.reservation_id
           OR NEW.room_id <> OLD.room_id OR NEW.valid_from <> OLD.valid_from OR NEW.valid_to <> OLD.valid_to OR NEW.vendor_ref <> OLD.vendor_ref
           OR NEW.issued_by <> OLD.issued_by OR NEW.issued_at <> OLD.issued_at THEN
            RAISE EXCEPTION 'hotel.room_keys: yalnız etkin kart iptal edilebilir';
        END IF;
    ELSIF TG_TABLE_NAME = 'group_blocks' THEN
        IF OLD.status = 'Cancelled' OR NEW.tenant_id <> OLD.tenant_id OR NEW.id <> OLD.id OR NEW.code <> OLD.code OR NEW.name <> OLD.name OR NEW.arrival <> OLD.arrival
           OR NEW.departure <> OLD.departure OR NEW.cut_off_date <> OLD.cut_off_date OR NEW.currency <> OLD.currency OR NEW.created_by <> OLD.created_by OR NEW.created_at <> OLD.created_at THEN
            RAISE EXCEPTION 'hotel.group_blocks: tanım değişmez; yalnız iptal edilir';
        END IF;
    ELSIF TG_TABLE_NAME = 'stay_packages' THEN
        IF NEW.tenant_id <> OLD.tenant_id OR NEW.id <> OLD.id OR NEW.code <> OLD.code OR NEW.name <> OLD.name OR NEW.room_type_id <> OLD.room_type_id OR NEW.currency <> OLD.currency
           OR NEW.room_amount <> OLD.room_amount OR NEW.created_by <> OLD.created_by OR NEW.created_at <> OLD.created_at OR (OLD.active = false AND NEW.active = true) THEN
            RAISE EXCEPTION 'hotel.stay_packages: tanım değişmez; yalnız pasife alınır';
        END IF;
    ELSIF TG_TABLE_NAME = 'housekeeping_tasks' THEN
        IF OLD.status IN ('Done','Cancelled') OR NEW.tenant_id <> OLD.tenant_id OR NEW.id <> OLD.id OR NEW.room_id <> OLD.room_id OR NEW.assigned_to <> OLD.assigned_to OR NEW.kind <> OLD.kind
           OR NEW.note IS DISTINCT FROM OLD.note OR NEW.created_by <> OLD.created_by OR NEW.created_at <> OLD.created_at
           OR NOT (NEW.status = OLD.status OR (OLD.status = 'Assigned' AND NEW.status IN ('InProgress','Done','Cancelled')) OR (OLD.status = 'InProgress' AND NEW.status IN ('Done','Cancelled'))) THEN
            RAISE EXCEPTION 'hotel.housekeeping_tasks: görev tanımı değişmez; durum Atandı→Sürüyor→Bitti/İptal yönünde ilerler';
        END IF;
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;
CREATE TRIGGER room_keys_guard BEFORE UPDATE OR DELETE ON hotel.room_keys FOR EACH ROW EXECUTE FUNCTION hotel.guard_front_office();
CREATE TRIGGER group_blocks_guard BEFORE UPDATE OR DELETE ON hotel.group_blocks FOR EACH ROW EXECUTE FUNCTION hotel.guard_front_office();
CREATE TRIGGER stay_packages_guard BEFORE UPDATE OR DELETE ON hotel.stay_packages FOR EACH ROW EXECUTE FUNCTION hotel.guard_front_office();
CREATE TRIGGER housekeeping_tasks_guard BEFORE UPDATE OR DELETE ON hotel.housekeeping_tasks FOR EACH ROW EXECUTE FUNCTION hotel.guard_front_office();
CREATE TRIGGER reservation_guarantees_immutable BEFORE UPDATE OR DELETE ON hotel.reservation_guarantees FOR EACH ROW EXECUTE FUNCTION hotel.forbid_change();
CREATE TRIGGER reservation_links_immutable BEFORE UPDATE OR DELETE ON hotel.reservation_links FOR EACH ROW EXECUTE FUNCTION hotel.forbid_change();
CREATE TRIGGER group_block_lines_immutable BEFORE UPDATE OR DELETE ON hotel.group_block_lines FOR EACH ROW EXECUTE FUNCTION hotel.forbid_change();
CREATE TRIGGER stay_package_components_immutable BEFORE UPDATE OR DELETE ON hotel.stay_package_components FOR EACH ROW EXECUTE FUNCTION hotel.forbid_change();

ALTER TABLE hotel.reservation_guarantees
    ADD CONSTRAINT ck_reservation_guarantees_kind CHECK (kind IN ('None','Deposit','Card','Company')),
    ADD CONSTRAINT ck_reservation_guarantees_amount CHECK ((kind = 'Deposit' AND deposit_amount > 0) OR (kind <> 'Deposit' AND deposit_amount = 0));
ALTER TABLE hotel.reservation_links ADD CONSTRAINT ck_reservation_links_kind CHECK (kind IN ('ModifiedFrom','MultiRoom','Block','Package'));
ALTER TABLE hotel.room_keys
    ADD CONSTRAINT ck_room_keys_status CHECK (status IN ('Active','Cancelled')),
    ADD CONSTRAINT ck_room_keys_range CHECK (valid_to > valid_from);
ALTER TABLE hotel.group_blocks
    ADD CONSTRAINT ck_group_blocks_status CHECK (status IN ('Active','Cancelled')),
    ADD CONSTRAINT ck_group_blocks_dates CHECK (departure > arrival AND cut_off_date <= arrival);
ALTER TABLE hotel.group_block_lines
    ADD CONSTRAINT ck_group_block_lines_rooms CHECK (rooms > 0),
    ADD CONSTRAINT ck_group_block_lines_rate CHECK (nightly_rate > 0);
ALTER TABLE hotel.stay_packages ADD CONSTRAINT ck_stay_packages_amount CHECK (room_amount > 0);
ALTER TABLE hotel.stay_package_components
    ADD CONSTRAINT ck_stay_package_components_amount CHECK (amount_per_night > 0),
    ADD CONSTRAINT ck_stay_package_components_kind CHECK (kind IN ('FoodBeverage','Spa','MeetingRoom','Laundry','Other'));
ALTER TABLE hotel.housekeeping_tasks
    ADD CONSTRAINT ck_housekeeping_tasks_status CHECK (status IN ('Assigned','InProgress','Done','Cancelled')),
    ADD CONSTRAINT ck_housekeeping_tasks_kind CHECK (kind IN ('Cleaning','Inspection','Turndown','DeepClean'));
");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
DROP TRIGGER IF EXISTS room_keys_guard ON hotel.room_keys;
DROP TRIGGER IF EXISTS group_blocks_guard ON hotel.group_blocks;
DROP TRIGGER IF EXISTS stay_packages_guard ON hotel.stay_packages;
DROP TRIGGER IF EXISTS housekeeping_tasks_guard ON hotel.housekeeping_tasks;
DROP FUNCTION IF EXISTS hotel.guard_front_office();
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
    IF OLD.room_id IS NOT NULL AND NEW.room_id IS DISTINCT FROM OLD.room_id AND TRUE THEN
        RAISE EXCEPTION 'hotel.reservations: oda ataması değiştirilemez';
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;
");

            migrationBuilder.DropTable(
                name: "group_block_lines",
                schema: "hotel");

            migrationBuilder.DropTable(
                name: "housekeeping_tasks",
                schema: "hotel");

            migrationBuilder.DropTable(
                name: "reservation_guarantees",
                schema: "hotel");

            migrationBuilder.DropTable(
                name: "reservation_links",
                schema: "hotel");

            migrationBuilder.DropTable(
                name: "room_keys",
                schema: "hotel");

            migrationBuilder.DropTable(
                name: "stay_package_components",
                schema: "hotel");

            migrationBuilder.DropTable(
                name: "group_blocks",
                schema: "hotel");

            migrationBuilder.DropTable(
                name: "stay_packages",
                schema: "hotel");

            migrationBuilder.AddForeignKey(
                name: "fk_folios_reservations_tenant_id_reservation_id",
                schema: "hotel",
                table: "folios",
                columns: new[] { "tenant_id", "reservation_id" },
                principalSchema: "hotel",
                principalTable: "reservations",
                principalColumns: new[] { "tenant_id", "id" },
                onDelete: ReferentialAction.Restrict);
        }
    }
}
