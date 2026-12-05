using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sgt.Modules.Hotel.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCasinoLink : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "room_comp_grants",
                schema: "hotel",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    comp_id = table.Column<Guid>(type: "uuid", nullable: false),
                    player_id = table.Column<Guid>(type: "uuid", nullable: false),
                    currency = table.Column<string>(type: "char(3)", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    granted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_room_comp_grants", x => new { x.tenant_id, x.comp_id });
                });

            migrationBuilder.CreateTable(
                name: "unmatched_room_charges",
                schema: "hotel",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    payment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tab_id = table.Column<Guid>(type: "uuid", nullable: false),
                    room_reference = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    currency = table.Column<string>(type: "char(3)", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    reason = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    status = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    assigned_reservation_id = table.Column<Guid>(type: "uuid", nullable: true),
                    note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    received_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    correlation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    touch = table.Column<int>(type: "integer", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_unmatched_room_charges", x => new { x.tenant_id, x.payment_id });
                });

            migrationBuilder.CreateIndex(
                name: "ix_room_comp_grants_tenant_id_player_id_currency",
                schema: "hotel",
                table: "room_comp_grants",
                columns: new[] { "tenant_id", "player_id", "currency" });

            migrationBuilder.CreateIndex(
                name: "ix_unmatched_room_charges_tenant_id_received_at_payment_id",
                schema: "hotel",
                table: "unmatched_room_charges",
                columns: new[] { "tenant_id", "received_at", "payment_id" });

            migrationBuilder.Sql(@"
ALTER TABLE hotel.room_comp_grants
    ADD CONSTRAINT ck_room_comp_grants_currency CHECK (currency IN ('TRY','EUR','GBP','USD')),
    ADD CONSTRAINT ck_room_comp_grants_amount CHECK (amount > 0);
CREATE TRIGGER room_comp_grants_immutable BEFORE UPDATE OR DELETE ON hotel.room_comp_grants FOR EACH ROW EXECUTE FUNCTION hotel.forbid_change();

ALTER TABLE hotel.unmatched_room_charges
    ADD CONSTRAINT ck_unmatched_status CHECK (status IN ('Pending','Assigned','Rejected')),
    ADD CONSTRAINT ck_unmatched_reason CHECK (reason IN ('NoStay','FolioClosed','RateMissing','Invalid')),
    ADD CONSTRAINT ck_unmatched_currency CHECK (currency IN ('TRY','EUR','GBP','USD','XXX')),
    ADD CONSTRAINT ck_unmatched_assigned CHECK ((status = 'Assigned') = (assigned_reservation_id IS NOT NULL));

-- Eşleşmeyen kayıt silinmez; sonuçlanan değişmez; tutar ve kaynak alanları sabit.
CREATE FUNCTION hotel.guard_unmatched() RETURNS trigger AS $$
BEGIN
    IF TG_OP = 'DELETE' THEN
        RAISE EXCEPTION 'hotel.unmatched_room_charges: DELETE yasak';
    END IF;
    IF OLD.status <> 'Pending' THEN
        RAISE EXCEPTION 'hotel.unmatched_room_charges: sonuçlanmış kayıt değiştirilemez';
    END IF;
    IF NEW.amount <> OLD.amount OR NEW.currency <> OLD.currency OR NEW.tab_id <> OLD.tab_id OR NEW.room_reference <> OLD.room_reference OR NEW.received_at <> OLD.received_at THEN
        RAISE EXCEPTION 'hotel.unmatched_room_charges: kaynak alanları değişmez';
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;
CREATE TRIGGER unmatched_room_charges_guard BEFORE UPDATE OR DELETE ON hotel.unmatched_room_charges FOR EACH ROW EXECUTE FUNCTION hotel.guard_unmatched();
");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
DROP TRIGGER IF EXISTS unmatched_room_charges_guard ON hotel.unmatched_room_charges;
DROP FUNCTION IF EXISTS hotel.guard_unmatched();
DROP TRIGGER IF EXISTS room_comp_grants_immutable ON hotel.room_comp_grants;");

            migrationBuilder.DropTable(
                name: "room_comp_grants",
                schema: "hotel");

            migrationBuilder.DropTable(
                name: "unmatched_room_charges",
                schema: "hotel");
        }
    }
}
