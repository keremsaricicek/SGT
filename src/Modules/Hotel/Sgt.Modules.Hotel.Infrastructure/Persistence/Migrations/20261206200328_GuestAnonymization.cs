using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sgt.Modules.Hotel.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class GuestAnonymization : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "anonymized_at",
                schema: "hotel",
                table: "guests",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "guest_anonymizations",
                schema: "hotel",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    guest_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    requested_by = table.Column<Guid>(type: "uuid", nullable: false),
                    requested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    request_terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    request_reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    request_correlation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    decided_by = table.Column<Guid>(type: "uuid", nullable: true),
                    decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    decision_terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    decision_reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    decision_correlation_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_guest_anonymizations", x => new { x.tenant_id, x.id });
                });

            migrationBuilder.CreateIndex(
                name: "ux_guest_anonymizations_one_pending",
                schema: "hotel",
                table: "guest_anonymizations",
                columns: new[] { "tenant_id", "guest_id" },
                unique: true,
                filter: "status = 'Pending'");

            // Spec 054 / ADR-0010: misafir kişisel alanları yalnız anonimleştirme komutuyla (anonymized_at dolarak) ve ANON-* değerlere değişir; geri alınamaz; silinmez.
            migrationBuilder.Sql(@"
ALTER TABLE hotel.guest_anonymizations
    ADD CONSTRAINT ck_guest_anonymizations_status CHECK (status IN ('Pending','Approved','Rejected')),
    ADD CONSTRAINT ck_guest_anonymizations_decision CHECK (
        (status = 'Pending' AND decided_by IS NULL AND decided_at IS NULL AND decision_terminal IS NULL AND decision_reason_code IS NULL AND decision_correlation_id IS NULL)
        OR (status IN ('Approved','Rejected') AND decided_by IS NOT NULL AND decided_at IS NOT NULL AND decided_by <> requested_by
            AND decision_terminal IS NOT NULL AND decision_reason_code IS NOT NULL AND decision_correlation_id IS NOT NULL)),
    ADD CONSTRAINT fk_guest_anonymizations_guest FOREIGN KEY (tenant_id, guest_id) REFERENCES hotel.guests (tenant_id, id);

CREATE FUNCTION hotel.guard_guest_anonymizations() RETURNS trigger AS $$
BEGIN
    IF TG_OP = 'DELETE' THEN RAISE EXCEPTION 'hotel.guest_anonymizations append-only: DELETE yasak'; END IF;
    IF OLD.status <> 'Pending' THEN RAISE EXCEPTION 'hotel.guest_anonymizations: karar verilmiş talep değiştirilemez'; END IF;
    IF NEW.tenant_id <> OLD.tenant_id OR NEW.id <> OLD.id OR NEW.guest_id <> OLD.guest_id OR NEW.requested_by <> OLD.requested_by OR NEW.requested_at <> OLD.requested_at
       OR NEW.request_terminal <> OLD.request_terminal OR NEW.request_reason_code <> OLD.request_reason_code OR NEW.request_correlation_id <> OLD.request_correlation_id THEN
        RAISE EXCEPTION 'hotel.guest_anonymizations: talep alanları değiştirilemez';
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;
CREATE TRIGGER guest_anonymizations_guard BEFORE UPDATE OR DELETE ON hotel.guest_anonymizations FOR EACH ROW EXECUTE FUNCTION hotel.guard_guest_anonymizations();

CREATE FUNCTION hotel.guard_guests() RETURNS trigger AS $$
BEGIN
    IF TG_OP = 'DELETE' THEN RAISE EXCEPTION 'hotel.guests: DELETE yasak (kayıtlar anonimleştirilir)'; END IF;
    IF NEW.tenant_id <> OLD.tenant_id OR NEW.id <> OLD.id THEN RAISE EXCEPTION 'hotel.guests: kimlik değiştirilemez'; END IF;
    IF OLD.anonymized_at IS NOT NULL AND NEW.anonymized_at IS DISTINCT FROM OLD.anonymized_at THEN RAISE EXCEPTION 'hotel.guests: anonimleştirme geri alınamaz'; END IF;
    IF NEW.first_name IS DISTINCT FROM OLD.first_name OR NEW.last_name IS DISTINCT FROM OLD.last_name OR NEW.birth_date IS DISTINCT FROM OLD.birth_date
       OR NEW.nationality IS DISTINCT FROM OLD.nationality OR NEW.document_type IS DISTINCT FROM OLD.document_type OR NEW.document_cipher IS DISTINCT FROM OLD.document_cipher
       OR NEW.document_index IS DISTINCT FROM OLD.document_index OR NEW.phone_cipher IS DISTINCT FROM OLD.phone_cipher THEN
        IF OLD.anonymized_at IS NOT NULL OR NEW.anonymized_at IS NULL THEN
            RAISE EXCEPTION 'hotel.guests: kişisel alanlar yalnız anonimleştirme komutuyla değişir';
        END IF;
        IF NEW.first_name <> 'ANON' OR NEW.last_name NOT LIKE 'ANON-%' OR NEW.birth_date IS NOT NULL OR NEW.phone_cipher IS NOT NULL
           OR NEW.nationality IS DISTINCT FROM OLD.nationality OR NEW.document_type IS DISTINCT FROM OLD.document_type THEN
            RAISE EXCEPTION 'hotel.guests: anonim değerler ANON-* olmalı';
        END IF;
    ELSIF NEW.anonymized_at IS DISTINCT FROM OLD.anonymized_at THEN
        RAISE EXCEPTION 'hotel.guests: anonymized_at yalnız anonim değerlerle birlikte set edilir';
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;
CREATE TRIGGER guests_guard BEFORE UPDATE OR DELETE ON hotel.guests FOR EACH ROW EXECUTE FUNCTION hotel.guard_guests();");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
DO $$ BEGIN
    IF EXISTS (SELECT 1 FROM hotel.guest_anonymizations) OR EXISTS (SELECT 1 FROM hotel.guests WHERE anonymized_at IS NOT NULL) THEN
        RAISE EXCEPTION 'Anonimleştirme kaydı var; geri dönüş yapılamaz (anonim veri geri getirilemez).';
    END IF;
END $$;
DROP TRIGGER IF EXISTS guests_guard ON hotel.guests;
DROP FUNCTION IF EXISTS hotel.guard_guests();
DROP TRIGGER IF EXISTS guest_anonymizations_guard ON hotel.guest_anonymizations;
DROP FUNCTION IF EXISTS hotel.guard_guest_anonymizations();");

            migrationBuilder.DropTable(
                name: "guest_anonymizations",
                schema: "hotel");

            migrationBuilder.DropColumn(
                name: "anonymized_at",
                schema: "hotel",
                table: "guests");
        }
    }
}
