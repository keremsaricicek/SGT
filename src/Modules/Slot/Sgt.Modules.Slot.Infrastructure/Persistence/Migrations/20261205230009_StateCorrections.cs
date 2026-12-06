using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sgt.Modules.Slot.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class StateCorrections : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "state_corrections",
                schema: "slot",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    machine_id = table.Column<Guid>(type: "uuid", nullable: false),
                    new_last_read_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    coin_in = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    coin_out = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    jackpot = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    games_played = table.Column<long>(type: "bigint", nullable: false),
                    cash_drop = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    reference = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    status = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    requested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    requested_by = table.Column<Guid>(type: "uuid", nullable: false),
                    requested_terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    requested_reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    requested_correlation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    decided_by = table.Column<Guid>(type: "uuid", nullable: true),
                    decided_terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    decided_reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    decided_correlation_id = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_state_corrections", x => x.id);
                    table.CheckConstraint("ck_state_corrections_four_eyes", "decided_by IS NULL OR decided_by <> requested_by");
                    table.CheckConstraint(
                        "ck_state_corrections_decision",
                        "(status = 'Pending' AND decided_by IS NULL AND decided_at IS NULL AND decided_terminal IS NULL AND decided_reason_code IS NULL AND decided_correlation_id IS NULL) OR (status IN ('Approved','Rejected') AND decided_by IS NOT NULL AND decided_at IS NOT NULL AND decided_terminal IS NOT NULL AND decided_reason_code IS NOT NULL AND decided_correlation_id IS NOT NULL)");
                    table.CheckConstraint("ck_state_corrections_status", "status IN ('Pending','Approved','Rejected')");
                });

            migrationBuilder.CreateIndex(
                name: "ix_state_corrections_tenant_id_reference",
                schema: "slot",
                table: "state_corrections",
                columns: new[] { "tenant_id", "reference" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_state_corrections_tenant_id_status_requested_at",
                schema: "slot",
                table: "state_corrections",
                columns: new[] { "tenant_id", "status", "requested_at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Yalnız geliştirme/test: tablo ve içindeki düzeltme istekleri silinir. Üretimde geri dönüş pg_dump yedeğindendir (ADR-0007); ileri migration yazılır.
            migrationBuilder.DropTable(
                name: "state_corrections",
                schema: "slot");
        }
    }
}
