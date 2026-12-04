using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sgt.Modules.Reporting.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialReporting : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "reporting");

            migrationBuilder.CreateTable(
                name: "inbox_messages",
                schema: "reporting",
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
                schema: "reporting",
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
                name: "target_proposals",
                schema: "reporting",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    period = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    requested_by = table.Column<Guid>(type: "uuid", nullable: false),
                    request_terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    request_reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    request_correlation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    requested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    decided_by = table.Column<Guid>(type: "uuid", nullable: true),
                    decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    decision_terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    decision_reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    decision_correlation_id = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_target_proposals", x => new { x.tenant_id, x.id });
                });

            migrationBuilder.CreateIndex(
                name: "ix_outbox_messages_next_attempt_at",
                schema: "reporting",
                table: "outbox_messages",
                column: "next_attempt_at",
                filter: "processed_at IS NULL AND dead_lettered = false");

            migrationBuilder.CreateIndex(
                name: "ix_outbox_messages_tenant_id_dead_lettered",
                schema: "reporting",
                table: "outbox_messages",
                columns: new[] { "tenant_id", "dead_lettered" });

            migrationBuilder.CreateIndex(
                name: "ix_target_proposals_tenant_id_requested_at_id",
                schema: "reporting",
                table: "target_proposals",
                columns: new[] { "tenant_id", "requested_at", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_target_proposals_tenant_id_status_decided_at",
                schema: "reporting",
                table: "target_proposals",
                columns: new[] { "tenant_id", "status", "decided_at" });

            migrationBuilder.CreateIndex(
                name: "ux_target_proposals_one_pending",
                schema: "reporting",
                table: "target_proposals",
                columns: new[] { "tenant_id", "period", "kind", "currency" },
                unique: true,
                filter: "status = 'Pending'");

            // Dört göz ve değişmezlik veritabanında da korunur (para kodu kontrol listesi: karar tablosu).
            migrationBuilder.Sql(@"
ALTER TABLE reporting.target_proposals
    ADD CONSTRAINT ck_target_proposals_status CHECK (status IN ('Pending','Approved','Rejected')),
    ADD CONSTRAINT ck_target_proposals_period CHECK (period IN ('Daily','Weekly')),
    ADD CONSTRAINT ck_target_proposals_kind CHECK (kind IN ('WinTarget','LossBudget')),
    ADD CONSTRAINT ck_target_proposals_currency CHECK (currency IN ('TRY','EUR','GBP','USD')),
    ADD CONSTRAINT ck_target_proposals_amount CHECK (amount > 0 AND amount <= 100000000),
    ADD CONSTRAINT ck_target_proposals_four_eyes CHECK (decided_by IS NULL OR decided_by <> requested_by),
    ADD CONSTRAINT ck_target_proposals_decision CHECK (
        (status = 'Pending' AND decided_by IS NULL AND decided_at IS NULL AND decision_terminal IS NULL AND decision_reason_code IS NULL AND decision_correlation_id IS NULL)
        OR (status <> 'Pending' AND decided_by IS NOT NULL AND decided_at IS NOT NULL AND decision_terminal IS NOT NULL AND decision_reason_code IS NOT NULL AND decision_correlation_id IS NOT NULL));

-- Öneri silinmez; yalnız Pending'den karar ile çıkar, talep alanları değişmez.
CREATE FUNCTION reporting.guard_target_proposals() RETURNS trigger AS $$
BEGIN
    IF TG_OP = 'DELETE' THEN
        RAISE EXCEPTION 'reporting.target_proposals: DELETE yasak';
    END IF;
    IF OLD.status <> 'Pending' THEN
        RAISE EXCEPTION 'reporting.target_proposals: karar verilmiş öneri değiştirilemez';
    END IF;
    IF NEW.status = 'Pending' THEN
        RAISE EXCEPTION 'reporting.target_proposals: bekleyen öneri yalnız karar ile güncellenir';
    END IF;
    IF NEW.tenant_id <> OLD.tenant_id OR NEW.id <> OLD.id OR NEW.period <> OLD.period OR NEW.kind <> OLD.kind OR NEW.currency <> OLD.currency
       OR NEW.amount <> OLD.amount OR NEW.note <> OLD.note OR NEW.requested_by <> OLD.requested_by OR NEW.request_terminal <> OLD.request_terminal
       OR NEW.request_reason_code <> OLD.request_reason_code OR NEW.request_correlation_id <> OLD.request_correlation_id OR NEW.requested_at <> OLD.requested_at THEN
        RAISE EXCEPTION 'reporting.target_proposals: talep alanları değiştirilemez';
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;
CREATE TRIGGER target_proposals_guard BEFORE UPDATE OR DELETE ON reporting.target_proposals FOR EACH ROW EXECUTE FUNCTION reporting.guard_target_proposals();");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
DROP TRIGGER IF EXISTS target_proposals_guard ON reporting.target_proposals;
DROP FUNCTION IF EXISTS reporting.guard_target_proposals();");

            migrationBuilder.DropTable(
                name: "inbox_messages",
                schema: "reporting");

            migrationBuilder.DropTable(
                name: "outbox_messages",
                schema: "reporting");

            migrationBuilder.DropTable(
                name: "target_proposals",
                schema: "reporting");
        }
    }
}
