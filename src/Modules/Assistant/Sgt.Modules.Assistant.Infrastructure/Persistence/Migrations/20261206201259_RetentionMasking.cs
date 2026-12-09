using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sgt.Modules.Assistant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RetentionMasking : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "arguments_masked_at",
                schema: "assistant",
                table: "tool_calls",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "note_masked_at",
                schema: "assistant",
                table: "stay_requests",
                type: "timestamp with time zone",
                nullable: true);

            // Spec 054 KK3/KK4 (ADR-0010): UPDATE yalnız saklama maskelemesine açıktır. stay_requests: karar verilmiş talebin notu '[anonim]' olur;
            // tool_calls: argüman özeti 64 sıfır olur. Diğer tüm alanlar değişmez; maskeleme geri alınamaz; DELETE yasak kalır.
            migrationBuilder.Sql(@"
CREATE OR REPLACE FUNCTION assistant.guard_stay_requests() RETURNS trigger AS $$
BEGIN
    IF TG_OP = 'DELETE' THEN
        RAISE EXCEPTION 'assistant.stay_requests: DELETE yasak';
    END IF;
    IF OLD.status <> 'Pending' AND OLD.note_masked_at IS NULL AND NEW.note_masked_at IS NOT NULL THEN
        IF NEW.note <> '[anonim]' OR NEW.status <> OLD.status OR NEW.decided_by IS DISTINCT FROM OLD.decided_by OR NEW.decided_at IS DISTINCT FROM OLD.decided_at
           OR NEW.decision_terminal IS DISTINCT FROM OLD.decision_terminal OR NEW.decision_reason_code IS DISTINCT FROM OLD.decision_reason_code
           OR NEW.decision_correlation_id IS DISTINCT FROM OLD.decision_correlation_id
           OR NEW.tenant_id <> OLD.tenant_id OR NEW.id <> OLD.id OR NEW.player_id <> OLD.player_id OR NEW.check_in <> OLD.check_in OR NEW.check_out <> OLD.check_out
           OR NEW.guests <> OLD.guests OR NEW.via_assistant <> OLD.via_assistant OR NEW.requested_by <> OLD.requested_by
           OR NEW.request_terminal <> OLD.request_terminal OR NEW.request_reason_code <> OLD.request_reason_code
           OR NEW.request_correlation_id <> OLD.request_correlation_id OR NEW.requested_at <> OLD.requested_at THEN
            RAISE EXCEPTION 'assistant.stay_requests: maskeleme yalnız notu değiştirir';
        END IF;
        RETURN NEW;
    END IF;
    IF NEW.note_masked_at IS DISTINCT FROM OLD.note_masked_at THEN
        RAISE EXCEPTION 'assistant.stay_requests: maskeleme yalnız karar verilmiş talepte yapılır ve geri alınamaz';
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

DROP TRIGGER tool_calls_append_only ON assistant.tool_calls;
CREATE FUNCTION assistant.guard_tool_calls() RETURNS trigger AS $$
BEGIN
    IF TG_OP = 'DELETE' THEN
        RAISE EXCEPTION 'assistant.tool_calls: DELETE yasak';
    END IF;
    IF OLD.arguments_masked_at IS NOT NULL OR NEW.arguments_masked_at IS NULL OR NEW.arguments_digest <> repeat('0', 64)
       OR NEW.tenant_id <> OLD.tenant_id OR NEW.id <> OLD.id OR NEW.session_id IS DISTINCT FROM OLD.session_id OR NEW.user_id <> OLD.user_id
       OR NEW.terminal <> OLD.terminal OR NEW.reason_code <> OLD.reason_code OR NEW.correlation_id <> OLD.correlation_id OR NEW.tool <> OLD.tool
       OR NEW.outcome <> OLD.outcome OR NEW.at <> OLD.at THEN
        RAISE EXCEPTION 'assistant.tool_calls: yalnız argüman özeti maskelenebilir (tek sefer)';
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;
CREATE TRIGGER tool_calls_guard BEFORE UPDATE OR DELETE ON assistant.tool_calls FOR EACH ROW EXECUTE FUNCTION assistant.guard_tool_calls();");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
DROP TRIGGER IF EXISTS tool_calls_guard ON assistant.tool_calls;
DROP FUNCTION IF EXISTS assistant.guard_tool_calls();
CREATE TRIGGER tool_calls_append_only BEFORE UPDATE OR DELETE ON assistant.tool_calls FOR EACH ROW EXECUTE FUNCTION assistant.deny_change();
CREATE OR REPLACE FUNCTION assistant.guard_stay_requests() RETURNS trigger AS $$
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
$$ LANGUAGE plpgsql;");

            migrationBuilder.DropColumn(
                name: "arguments_masked_at",
                schema: "assistant",
                table: "tool_calls");

            migrationBuilder.DropColumn(
                name: "note_masked_at",
                schema: "assistant",
                table: "stay_requests");
        }
    }
}
