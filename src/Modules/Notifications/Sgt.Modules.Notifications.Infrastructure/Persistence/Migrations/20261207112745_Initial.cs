using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sgt.Modules.Notifications.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Initial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "notifications");

            migrationBuilder.CreateTable(
                name: "inbox_messages",
                schema: "notifications",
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
                name: "notification_reads",
                schema: "notifications",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    notification_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    read_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_notification_reads", x => new { x.tenant_id, x.notification_id, x.user_id });
                });

            migrationBuilder.CreateTable(
                name: "notifications",
                schema: "notifications",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    severity = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    title = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    body = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    target_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    target_permission = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    source_key = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_notifications", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_notifications_kind", "kind IN ('THRESHOLD_EXCEEDED','APPROVAL_PENDING','METER_DECREASE','COUNT_VARIANCE','JACKPOT_HIT','ANNOUNCEMENT','SYSTEM')");
                    table.CheckConstraint("ck_notifications_severity", "severity IN ('Info','Warning','Critical')");
                    table.CheckConstraint("ck_notifications_target", "target_user_id IS NULL OR target_permission IS NULL");
                    table.CheckConstraint("ck_notifications_text", "length(btrim(title)) BETWEEN 1 AND 120 AND length(btrim(body)) BETWEEN 1 AND 500");
                });

            migrationBuilder.CreateTable(
                name: "outbox_messages",
                schema: "notifications",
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

            migrationBuilder.CreateIndex(
                name: "ix_notification_reads_tenant_id_user_id",
                schema: "notifications",
                table: "notification_reads",
                columns: new[] { "tenant_id", "user_id" });

            migrationBuilder.CreateIndex(
                name: "ix_notifications_tenant_id_created_at_id",
                schema: "notifications",
                table: "notifications",
                columns: new[] { "tenant_id", "created_at", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_notifications_tenant_id_kind_source_key",
                schema: "notifications",
                table: "notifications",
                columns: new[] { "tenant_id", "kind", "source_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_outbox_messages_next_attempt_at",
                schema: "notifications",
                table: "outbox_messages",
                column: "next_attempt_at",
                filter: "processed_at IS NULL AND dead_lettered = false");

            migrationBuilder.CreateIndex(
                name: "ix_outbox_messages_tenant_id_dead_lettered",
                schema: "notifications",
                table: "outbox_messages",
                columns: new[] { "tenant_id", "dead_lettered" });

            migrationBuilder.Sql(@"
CREATE FUNCTION notifications.reject_record_mutation() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    RAISE EXCEPTION '% kaydı değiştirilemez veya silinemez (append-only).', TG_TABLE_NAME;
END $$;
CREATE TRIGGER notifications_guard BEFORE UPDATE OR DELETE ON notifications.notifications FOR EACH ROW EXECUTE FUNCTION notifications.reject_record_mutation();
CREATE TRIGGER notifications_no_truncate BEFORE TRUNCATE ON notifications.notifications FOR EACH STATEMENT EXECUTE FUNCTION notifications.reject_record_mutation();
CREATE TRIGGER notification_reads_guard BEFORE UPDATE OR DELETE ON notifications.notification_reads FOR EACH ROW EXECUTE FUNCTION notifications.reject_record_mutation();
CREATE TRIGGER notification_reads_no_truncate BEFORE TRUNCATE ON notifications.notification_reads FOR EACH STATEMENT EXECUTE FUNCTION notifications.reject_record_mutation();
");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS notifications.reject_record_mutation() CASCADE;");
            migrationBuilder.DropTable(
                name: "inbox_messages",
                schema: "notifications");

            migrationBuilder.DropTable(
                name: "notification_reads",
                schema: "notifications");

            migrationBuilder.DropTable(
                name: "notifications",
                schema: "notifications");

            migrationBuilder.DropTable(
                name: "outbox_messages",
                schema: "notifications");
        }
    }
}
