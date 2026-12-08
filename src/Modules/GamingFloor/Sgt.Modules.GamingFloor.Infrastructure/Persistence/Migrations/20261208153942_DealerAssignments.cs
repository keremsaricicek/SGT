using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sgt.Modules.GamingFloor.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DealerAssignments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "dealer_assignments",
                schema: "gaming_floor",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    table_id = table.Column<Guid>(type: "uuid", nullable: false),
                    table_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    dealer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    dealer_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ended_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    correlation_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_dealer_assignments", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_dealer_assignments_code", "dealer_code ~ '^[A-Z0-9-]{1,20}$'");
                    table.CheckConstraint("ck_dealer_assignments_period", "ended_at IS NULL OR ended_at >= started_at");
                });

            migrationBuilder.CreateIndex(
                name: "ix_dealer_assignments_tenant_id_started_at",
                schema: "gaming_floor",
                table: "dealer_assignments",
                columns: new[] { "tenant_id", "started_at" });

            migrationBuilder.CreateIndex(
                name: "ux_dealer_assignments_open_dealer",
                schema: "gaming_floor",
                table: "dealer_assignments",
                columns: new[] { "tenant_id", "dealer_id" },
                unique: true,
                filter: "ended_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ux_dealer_assignments_open_table",
                schema: "gaming_floor",
                table: "dealer_assignments",
                columns: new[] { "tenant_id", "table_id" },
                unique: true,
                filter: "ended_at IS NULL");

            // Atama silinmez; yalnız ended_at bir kez (NULL -> değer) yazılabilir.
            migrationBuilder.Sql("""
                CREATE FUNCTION gaming_floor.guard_dealer_assignments() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF TG_OP = 'DELETE' THEN
                        RAISE EXCEPTION 'dealer_assignments silinemez';
                    END IF;
                    IF OLD.ended_at IS NOT NULL
                       OR NEW.ended_at IS NULL
                       OR (NEW.tenant_id, NEW.id, NEW.table_id, NEW.table_code, NEW.dealer_id, NEW.dealer_code, NEW.started_at, NEW.actor_id, NEW.terminal, NEW.reason_code, NEW.correlation_id)
                          IS DISTINCT FROM (OLD.tenant_id, OLD.id, OLD.table_id, OLD.table_code, OLD.dealer_id, OLD.dealer_code, OLD.started_at, OLD.actor_id, OLD.terminal, OLD.reason_code, OLD.correlation_id) THEN
                        RAISE EXCEPTION 'dealer_assignments yalniz ended_at bir kez yazilabilir';
                    END IF;
                    RETURN NEW;
                END $$;
                CREATE TRIGGER dealer_assignments_guard BEFORE UPDATE OR DELETE ON gaming_floor.dealer_assignments
                    FOR EACH ROW EXECUTE FUNCTION gaming_floor.guard_dealer_assignments();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS dealer_assignments_guard ON gaming_floor.dealer_assignments; DROP FUNCTION IF EXISTS gaming_floor.guard_dealer_assignments();");
            migrationBuilder.DropTable(
                name: "dealer_assignments",
                schema: "gaming_floor");
        }
    }
}
