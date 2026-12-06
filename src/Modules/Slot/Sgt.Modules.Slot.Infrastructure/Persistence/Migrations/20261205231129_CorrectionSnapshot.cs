using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sgt.Modules.Slot.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CorrectionSnapshot : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Eski bekleyen istekler 0001-01-01 ile "süresi dolmuş" görünmesin: önce boş eklenir, istek zamanı + 24 saat (StateCorrection.Lifetime) ile doldurulur, sonra zorunlu yapılır.
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "expires_at",
                schema: "slot",
                table: "state_corrections",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.Sql("UPDATE slot.state_corrections SET expires_at = requested_at + interval '24 hours';");

            migrationBuilder.AlterColumn<DateTimeOffset>(
                name: "expires_at",
                schema: "slot",
                table: "state_corrections",
                type: "timestamp with time zone",
                nullable: false,
                oldClrType: typeof(DateTimeOffset),
                oldType: "timestamp with time zone",
                oldNullable: true);

            migrationBuilder.AddColumn<long>(
                name: "machine_version",
                schema: "slot",
                table: "state_corrections",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<decimal>(
                name: "prev_cash_drop",
                schema: "slot",
                table: "state_corrections",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "prev_coin_in",
                schema: "slot",
                table: "state_corrections",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "prev_coin_out",
                schema: "slot",
                table: "state_corrections",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "prev_games_played",
                schema: "slot",
                table: "state_corrections",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "prev_jackpot",
                schema: "slot",
                table: "state_corrections",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "prev_last_read_at",
                schema: "slot",
                table: "state_corrections",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "supersedes_readings",
                schema: "slot",
                table: "state_corrections",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddCheckConstraint(
                name: "ck_state_corrections_counters",
                schema: "slot",
                table: "state_corrections",
                sql: "coin_in >= 0 AND coin_out >= 0 AND jackpot >= 0 AND games_played >= 0 AND cash_drop >= 0 AND machine_version >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "ck_state_corrections_prev_counters",
                schema: "slot",
                table: "state_corrections",
                sql: "(prev_coin_in IS NULL OR prev_coin_in >= 0) AND (prev_coin_out IS NULL OR prev_coin_out >= 0) AND (prev_jackpot IS NULL OR prev_jackpot >= 0) AND (prev_games_played IS NULL OR prev_games_played >= 0) AND (prev_cash_drop IS NULL OR prev_cash_drop >= 0)");

            // Düzeltme isteği durum makinesi veritabanında da korunur: karar verilmiş (Approved/Rejected) kayıt geri dönmez ve değişmez,
            // bekleyen kayıtta istek alanları değişmez (yalnız status/decided_* ilerler; tutarlılığı ck_state_corrections_decision denetler).
            // Kayıt silinemez ve TRUNCATE edilemez (denetim izi).
            migrationBuilder.Sql(@"
CREATE FUNCTION slot.guard_state_correction_update() RETURNS trigger AS $$
BEGIN
    IF OLD.status <> 'Pending' THEN
        RAISE EXCEPTION 'state_corrections: karar verilmis kayit degistirilemez (%)', OLD.id;
    END IF;
    IF ROW(NEW.id, NEW.tenant_id, NEW.machine_id, NEW.new_last_read_at, NEW.coin_in, NEW.coin_out, NEW.jackpot, NEW.games_played, NEW.cash_drop,
           NEW.note, NEW.reference, NEW.requested_at, NEW.requested_by, NEW.requested_terminal, NEW.requested_reason_code, NEW.requested_correlation_id,
           NEW.expires_at, NEW.machine_version, NEW.supersedes_readings, NEW.prev_last_read_at, NEW.prev_coin_in, NEW.prev_coin_out, NEW.prev_jackpot,
           NEW.prev_games_played, NEW.prev_cash_drop)
       IS DISTINCT FROM
       ROW(OLD.id, OLD.tenant_id, OLD.machine_id, OLD.new_last_read_at, OLD.coin_in, OLD.coin_out, OLD.jackpot, OLD.games_played, OLD.cash_drop,
           OLD.note, OLD.reference, OLD.requested_at, OLD.requested_by, OLD.requested_terminal, OLD.requested_reason_code, OLD.requested_correlation_id,
           OLD.expires_at, OLD.machine_version, OLD.supersedes_readings, OLD.prev_last_read_at, OLD.prev_coin_in, OLD.prev_coin_out, OLD.prev_jackpot,
           OLD.prev_games_played, OLD.prev_cash_drop) THEN
        RAISE EXCEPTION 'state_corrections: istek alanlari degistirilemez (%)', OLD.id;
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;

CREATE TRIGGER state_corrections_guard_update
BEFORE UPDATE ON slot.state_corrections
FOR EACH ROW EXECUTE FUNCTION slot.guard_state_correction_update();

CREATE TRIGGER state_corrections_append_only_delete
BEFORE DELETE ON slot.state_corrections
FOR EACH ROW EXECUTE FUNCTION slot.reject_value_record_mutation();

CREATE TRIGGER state_corrections_no_truncate
BEFORE TRUNCATE ON slot.state_corrections
FOR EACH STATEMENT EXECUTE FUNCTION slot.reject_value_record_mutation();");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Yalnız geliştirme/test (ADR-0007: üretimde geri dönüş pg_dump yedeğinden; ileri düzeltme migration'ı yazılır). Kolonlar düşünce önceki durum anlık görüntüsü
            // ve süre bilgisi kaybolur; bekleyen istekler bu yüzden yeniden açılmalıdır. Tetikleyiciler ve kısıtlar önce kaldırılır.
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS state_corrections_no_truncate ON slot.state_corrections;");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS state_corrections_append_only_delete ON slot.state_corrections;");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS state_corrections_guard_update ON slot.state_corrections;");
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS slot.guard_state_correction_update();");

            migrationBuilder.DropCheckConstraint(
                name: "ck_state_corrections_prev_counters",
                schema: "slot",
                table: "state_corrections");

            migrationBuilder.DropCheckConstraint(
                name: "ck_state_corrections_counters",
                schema: "slot",
                table: "state_corrections");

            migrationBuilder.DropColumn(
                name: "expires_at",
                schema: "slot",
                table: "state_corrections");

            migrationBuilder.DropColumn(
                name: "machine_version",
                schema: "slot",
                table: "state_corrections");

            migrationBuilder.DropColumn(
                name: "prev_cash_drop",
                schema: "slot",
                table: "state_corrections");

            migrationBuilder.DropColumn(
                name: "prev_coin_in",
                schema: "slot",
                table: "state_corrections");

            migrationBuilder.DropColumn(
                name: "prev_coin_out",
                schema: "slot",
                table: "state_corrections");

            migrationBuilder.DropColumn(
                name: "prev_games_played",
                schema: "slot",
                table: "state_corrections");

            migrationBuilder.DropColumn(
                name: "prev_jackpot",
                schema: "slot",
                table: "state_corrections");

            migrationBuilder.DropColumn(
                name: "prev_last_read_at",
                schema: "slot",
                table: "state_corrections");

            migrationBuilder.DropColumn(
                name: "supersedes_readings",
                schema: "slot",
                table: "state_corrections");
        }
    }
}
