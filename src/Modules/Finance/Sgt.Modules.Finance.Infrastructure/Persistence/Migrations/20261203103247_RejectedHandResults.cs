using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sgt.Modules.Finance.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RejectedHandResults : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "rejected_hand_results",
                schema: "finance",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    player_id = table.Column<Guid>(type: "uuid", nullable: false),
                    table_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    currency = table.Column<string>(type: "character(3)", nullable: false),
                    chip_delta = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    error_code = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    correlation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    rejected_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    status = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    kind = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    bet = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    resolved_by = table.Column<Guid>(type: "uuid", nullable: true),
                    resolved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    resolved_terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    resolved_reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    resolved_correlation_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_rejected_hand_results", x => new { x.tenant_id, x.request_id });
                    table.CheckConstraint("ck_rejected_hand_results_bet", "bet IS NULL OR bet > 0");
                    table.CheckConstraint("ck_rejected_hand_results_kind", "kind IN ('Hand','Adjustment')");
                    table.CheckConstraint("ck_rejected_hand_results_currency", "currency IN ('TRY','EUR','GBP','USD')");
                    table.CheckConstraint("ck_rejected_hand_results_resolved", "(status <> 'Retryable' OR resolved_at IS NULL) AND (status <> 'Applied' OR (resolved_at IS NOT NULL AND resolved_by IS NOT NULL))");
                    table.CheckConstraint("ck_rejected_hand_results_status", "status IN ('Retryable','Rejected','Applied')");
                });

            migrationBuilder.CreateIndex(
                name: "ix_rejected_hand_results_tenant_id_status_rejected_at",
                schema: "finance",
                table: "rejected_hand_results",
                columns: new[] { "tenant_id", "status", "rejected_at" });

            // Kayıt silinmez; yalnız Retryable'dan Applied/Rejected'a TEK yönlü karar alanları (durum, yeni hata kodu, çözümleme denetimi) yazılabilir.
            migrationBuilder.Sql(@"
CREATE FUNCTION finance.guard_rejected_hand_results() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF TG_OP = 'DELETE' THEN
        RAISE EXCEPTION 'rejected_hand_results kaydı silinemez.';
    END IF;
    IF OLD.status <> 'Retryable' OR NEW.status = 'Retryable' THEN
        RAISE EXCEPTION 'rejected_hand_results yalnız Retryable''dan karara bağlanabilir (tek yönlü).';
    END IF;
    IF (NEW.tenant_id, NEW.request_id, NEW.player_id, NEW.table_code, NEW.currency, NEW.chip_delta, NEW.actor_id, NEW.terminal, NEW.reason_code,
        NEW.correlation_id, NEW.occurred_at, NEW.rejected_at, NEW.bet, NEW.kind) IS DISTINCT FROM
       (OLD.tenant_id, OLD.request_id, OLD.player_id, OLD.table_code, OLD.currency, OLD.chip_delta, OLD.actor_id, OLD.terminal, OLD.reason_code,
        OLD.correlation_id, OLD.occurred_at, OLD.rejected_at, OLD.bet, OLD.kind) THEN
        RAISE EXCEPTION 'rejected_hand_results asıl alanları değişmez.';
    END IF;
    RETURN NEW;
END $$;
CREATE TRIGGER rejected_hand_results_guard BEFORE UPDATE OR DELETE ON finance.rejected_hand_results
FOR EACH ROW EXECUTE FUNCTION finance.guard_rejected_hand_results();");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Reddedilmiş el sonucu kaydı (denetim kanıtı) varken geri dönülmez; silinmez.
            migrationBuilder.Sql(@"
DO $$ BEGIN
    IF EXISTS (SELECT 1 FROM finance.rejected_hand_results) THEN
        RAISE EXCEPTION 'Reddedilmiş el sonucu kaydı var; geri dönüş yapılamaz (kayıt silinmez).';
    END IF;
END $$;
DROP TRIGGER IF EXISTS rejected_hand_results_guard ON finance.rejected_hand_results;
DROP FUNCTION IF EXISTS finance.guard_rejected_hand_results();");

            migrationBuilder.DropTable(
                name: "rejected_hand_results",
                schema: "finance");
        }
    }
}
