using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sgt.Modules.Assistant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialAssistant : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "assistant");

            migrationBuilder.CreateTable(
                name: "action_proposals",
                schema: "assistant",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    session_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    parameters_encrypted = table.Column<string>(type: "text", nullable: false),
                    proposer = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    resolved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    failure_code = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_action_proposals", x => new { x.tenant_id, x.id });
                });

            migrationBuilder.CreateTable(
                name: "inbox_messages",
                schema: "assistant",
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
                schema: "assistant",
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
                name: "sessions",
                schema: "assistant",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    last_activity_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_sessions", x => new { x.tenant_id, x.id });
                });

            migrationBuilder.CreateTable(
                name: "stay_requests",
                schema: "assistant",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    player_id = table.Column<Guid>(type: "uuid", nullable: false),
                    check_in = table.Column<DateOnly>(type: "date", nullable: false),
                    check_out = table.Column<DateOnly>(type: "date", nullable: false),
                    guests = table.Column<int>(type: "integer", nullable: false),
                    note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    via_assistant = table.Column<bool>(type: "boolean", nullable: false),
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
                    table.PrimaryKey("pk_stay_requests", x => new { x.tenant_id, x.id });
                });

            migrationBuilder.CreateTable(
                name: "tool_calls",
                schema: "assistant",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    session_id = table.Column<Guid>(type: "uuid", nullable: true),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    correlation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tool = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    outcome = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    arguments_digest = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_tool_calls", x => new { x.tenant_id, x.id });
                });

            migrationBuilder.CreateTable(
                name: "work_items",
                schema: "assistant",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    source_id = table.Column<Guid>(type: "uuid", nullable: false),
                    player_id = table.Column<Guid>(type: "uuid", nullable: false),
                    check_in = table.Column<DateOnly>(type: "date", nullable: false),
                    check_out = table.Column<DateOnly>(type: "date", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    completed_by = table.Column<Guid>(type: "uuid", nullable: true),
                    completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_work_items", x => new { x.tenant_id, x.id });
                });

            migrationBuilder.CreateTable(
                name: "session_messages",
                schema: "assistant",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    session_id = table.Column<Guid>(type: "uuid", nullable: false),
                    seq = table.Column<int>(type: "integer", nullable: false),
                    role = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    content_encrypted = table.Column<string>(type: "text", nullable: false),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_session_messages", x => new { x.tenant_id, x.session_id, x.seq });
                    table.ForeignKey(
                        name: "fk_session_messages_sessions_tenant_id_session_id",
                        columns: x => new { x.tenant_id, x.session_id },
                        principalSchema: "assistant",
                        principalTable: "sessions",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_action_proposals_tenant_id_created_at",
                schema: "assistant",
                table: "action_proposals",
                columns: new[] { "tenant_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_outbox_messages_next_attempt_at",
                schema: "assistant",
                table: "outbox_messages",
                column: "next_attempt_at",
                filter: "processed_at IS NULL AND dead_lettered = false");

            migrationBuilder.CreateIndex(
                name: "ix_outbox_messages_tenant_id_dead_lettered",
                schema: "assistant",
                table: "outbox_messages",
                columns: new[] { "tenant_id", "dead_lettered" });

            migrationBuilder.CreateIndex(
                name: "ix_sessions_tenant_id_last_activity_at",
                schema: "assistant",
                table: "sessions",
                columns: new[] { "tenant_id", "last_activity_at" });

            migrationBuilder.CreateIndex(
                name: "ix_sessions_tenant_id_user_id_last_activity_at",
                schema: "assistant",
                table: "sessions",
                columns: new[] { "tenant_id", "user_id", "last_activity_at" });

            migrationBuilder.CreateIndex(
                name: "ix_stay_requests_tenant_id_requested_at_id",
                schema: "assistant",
                table: "stay_requests",
                columns: new[] { "tenant_id", "requested_at", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_stay_requests_tenant_id_status_requested_at",
                schema: "assistant",
                table: "stay_requests",
                columns: new[] { "tenant_id", "status", "requested_at" });

            migrationBuilder.CreateIndex(
                name: "ix_tool_calls_tenant_id_at",
                schema: "assistant",
                table: "tool_calls",
                columns: new[] { "tenant_id", "at" });

            migrationBuilder.CreateIndex(
                name: "ix_work_items_tenant_id_created_at_id",
                schema: "assistant",
                table: "work_items",
                columns: new[] { "tenant_id", "created_at", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_work_items_tenant_id_kind_source_id",
                schema: "assistant",
                table: "work_items",
                columns: new[] { "tenant_id", "kind", "source_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_work_items_tenant_id_status_created_at",
                schema: "assistant",
                table: "work_items",
                columns: new[] { "tenant_id", "status", "created_at" });

            // Değer/karar kayıtları ve kişisel veri kuralları veritabanında da korunur (para kodu kontrol listesi, Spec 048-050).
            migrationBuilder.Sql(@"
ALTER TABLE assistant.session_messages
    ADD CONSTRAINT ck_session_messages_role CHECK (role IN ('User','Assistant','Tool')),
    ADD CONSTRAINT ck_session_messages_seq CHECK (seq >= 0 AND seq < 200);

ALTER TABLE assistant.tool_calls
    ADD CONSTRAINT ck_tool_calls_outcome CHECK (outcome IN ('Succeeded','Denied','Rejected','Failed'));

ALTER TABLE assistant.action_proposals
    ADD CONSTRAINT ck_action_proposals_status CHECK (status IN ('Pending','Confirmed','Cancelled','Failed')),
    ADD CONSTRAINT ck_action_proposals_kind CHECK (kind IN ('stay_request.create')),
    ADD CONSTRAINT ck_action_proposals_expiry CHECK (expires_at > created_at),
    ADD CONSTRAINT ck_action_proposals_resolution CHECK ((status = 'Pending') = (resolved_at IS NULL));

ALTER TABLE assistant.stay_requests
    ADD CONSTRAINT ck_stay_requests_status CHECK (status IN ('Pending','Approved','Rejected')),
    ADD CONSTRAINT ck_stay_requests_dates CHECK (check_out > check_in AND check_out - check_in <= 30),
    ADD CONSTRAINT ck_stay_requests_guests CHECK (guests BETWEEN 1 AND 10),
    ADD CONSTRAINT ck_stay_requests_four_eyes CHECK (decided_by IS NULL OR decided_by <> requested_by),
    ADD CONSTRAINT ck_stay_requests_decision CHECK (
        (status = 'Pending' AND decided_by IS NULL AND decided_at IS NULL AND decision_terminal IS NULL AND decision_reason_code IS NULL AND decision_correlation_id IS NULL)
        OR (status <> 'Pending' AND decided_by IS NOT NULL AND decided_at IS NOT NULL AND decision_terminal IS NOT NULL AND decision_reason_code IS NOT NULL AND decision_correlation_id IS NOT NULL));

ALTER TABLE assistant.work_items
    ADD CONSTRAINT ck_work_items_status CHECK (status IN ('Open','Done')),
    ADD CONSTRAINT ck_work_items_kind CHECK (kind IN ('StayArrangement')),
    ADD CONSTRAINT ck_work_items_completion CHECK ((status = 'Open' AND completed_by IS NULL AND completed_at IS NULL) OR (status = 'Done' AND completed_by IS NOT NULL AND completed_at IS NOT NULL));

-- Araç çağrı günlüğü append-only: UPDATE/DELETE yok.
CREATE FUNCTION assistant.deny_change() RETURNS trigger AS $$
BEGIN
    RAISE EXCEPTION '%.%: % yasak (append-only)', TG_TABLE_SCHEMA, TG_TABLE_NAME, TG_OP;
END;
$$ LANGUAGE plpgsql;
CREATE TRIGGER tool_calls_append_only BEFORE UPDATE OR DELETE ON assistant.tool_calls FOR EACH ROW EXECUTE FUNCTION assistant.deny_change();

-- Mesaj yalnız eklenir (içerik değişmez); silme saklama süresi/kullanıcı silmesi içindir (oturumla birlikte).
CREATE TRIGGER session_messages_no_update BEFORE UPDATE ON assistant.session_messages FOR EACH ROW EXECUTE FUNCTION assistant.deny_change();

-- Öneri: yalnız Pending'den çıkış; tür/parametre/öneren değişmez. Silme yalnız saklama süresi temizliği içindir.
CREATE FUNCTION assistant.guard_action_proposals() RETURNS trigger AS $$
BEGIN
    IF OLD.status <> 'Pending' THEN
        RAISE EXCEPTION 'assistant.action_proposals: sonuçlanmış öneri değiştirilemez';
    END IF;
    IF NEW.status = 'Pending' THEN
        RAISE EXCEPTION 'assistant.action_proposals: bekleyen öneri yalnız sonuçlanarak güncellenir';
    END IF;
    IF NEW.tenant_id <> OLD.tenant_id OR NEW.id <> OLD.id OR NEW.session_id <> OLD.session_id OR NEW.kind <> OLD.kind
       OR NEW.parameters_encrypted <> OLD.parameters_encrypted OR NEW.proposer <> OLD.proposer OR NEW.created_at <> OLD.created_at OR NEW.expires_at <> OLD.expires_at THEN
        RAISE EXCEPTION 'assistant.action_proposals: öneri alanları değiştirilemez';
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;
CREATE TRIGGER action_proposals_guard BEFORE UPDATE ON assistant.action_proposals FOR EACH ROW EXECUTE FUNCTION assistant.guard_action_proposals();

-- Konaklama talebi silinmez; yalnız Pending'den karar ile çıkar, talep alanları değişmez (Spec 050 KK6).
CREATE FUNCTION assistant.guard_stay_requests() RETURNS trigger AS $$
BEGIN
    IF TG_OP = 'DELETE' THEN
        RAISE EXCEPTION 'assistant.stay_requests: DELETE yasak';
    END IF;
    IF OLD.status <> 'Pending' THEN
        RAISE EXCEPTION 'assistant.stay_requests: karar verilmiş talep değiştirilemez';
    END IF;
    IF NEW.status = 'Pending' THEN
        RAISE EXCEPTION 'assistant.stay_requests: bekleyen talep yalnız karar ile güncellenir';
    END IF;
    IF NEW.tenant_id <> OLD.tenant_id OR NEW.id <> OLD.id OR NEW.player_id <> OLD.player_id OR NEW.check_in <> OLD.check_in OR NEW.check_out <> OLD.check_out
       OR NEW.guests <> OLD.guests OR NEW.note <> OLD.note OR NEW.via_assistant <> OLD.via_assistant OR NEW.requested_by <> OLD.requested_by
       OR NEW.request_terminal <> OLD.request_terminal OR NEW.request_reason_code <> OLD.request_reason_code
       OR NEW.request_correlation_id <> OLD.request_correlation_id OR NEW.requested_at <> OLD.requested_at THEN
        RAISE EXCEPTION 'assistant.stay_requests: talep alanları değiştirilemez';
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;
CREATE TRIGGER stay_requests_guard BEFORE UPDATE OR DELETE ON assistant.stay_requests FOR EACH ROW EXECUTE FUNCTION assistant.guard_stay_requests();

-- İş listesi öğesi silinmez; yalnız Open'dan Done'a geçer, diğer alanlar değişmez.
CREATE FUNCTION assistant.guard_work_items() RETURNS trigger AS $$
BEGIN
    IF TG_OP = 'DELETE' THEN
        RAISE EXCEPTION 'assistant.work_items: DELETE yasak';
    END IF;
    IF OLD.status <> 'Open' OR NEW.status <> 'Done' THEN
        RAISE EXCEPTION 'assistant.work_items: yalnız açık iş tamamlanır';
    END IF;
    IF NEW.tenant_id <> OLD.tenant_id OR NEW.id <> OLD.id OR NEW.kind <> OLD.kind OR NEW.source_id <> OLD.source_id OR NEW.player_id <> OLD.player_id
       OR NEW.check_in <> OLD.check_in OR NEW.check_out <> OLD.check_out OR NEW.created_at <> OLD.created_at THEN
        RAISE EXCEPTION 'assistant.work_items: iş alanları değiştirilemez';
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;
CREATE TRIGGER work_items_guard BEFORE UPDATE OR DELETE ON assistant.work_items FOR EACH ROW EXECUTE FUNCTION assistant.guard_work_items();");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
DROP TRIGGER IF EXISTS work_items_guard ON assistant.work_items;
DROP TRIGGER IF EXISTS stay_requests_guard ON assistant.stay_requests;
DROP TRIGGER IF EXISTS action_proposals_guard ON assistant.action_proposals;
DROP TRIGGER IF EXISTS session_messages_no_update ON assistant.session_messages;
DROP TRIGGER IF EXISTS tool_calls_append_only ON assistant.tool_calls;
DROP FUNCTION IF EXISTS assistant.guard_work_items();
DROP FUNCTION IF EXISTS assistant.guard_stay_requests();
DROP FUNCTION IF EXISTS assistant.guard_action_proposals();
DROP FUNCTION IF EXISTS assistant.deny_change();");

            migrationBuilder.DropTable(
                name: "action_proposals",
                schema: "assistant");

            migrationBuilder.DropTable(
                name: "inbox_messages",
                schema: "assistant");

            migrationBuilder.DropTable(
                name: "outbox_messages",
                schema: "assistant");

            migrationBuilder.DropTable(
                name: "session_messages",
                schema: "assistant");

            migrationBuilder.DropTable(
                name: "stay_requests",
                schema: "assistant");

            migrationBuilder.DropTable(
                name: "tool_calls",
                schema: "assistant");

            migrationBuilder.DropTable(
                name: "work_items",
                schema: "assistant");

            migrationBuilder.DropTable(
                name: "sessions",
                schema: "assistant");
        }
    }
}
