using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sgt.Modules.Hotel.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class GuestProfile : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "notes_cipher",
                schema: "hotel",
                table: "guests",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "preferences_cipher",
                schema: "hotel",
                table: "guests",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "vip_level",
                schema: "hotel",
                table: "guests",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "None");

            migrationBuilder.AddCheckConstraint(
                name: "ck_guests_vip_level",
                schema: "hotel",
                table: "guests",
                sql: "vip_level IN ('None','Vip','Vvip')");

            // Anonim misafirde tercih/not/VIP kalamaz (anonimleştirme komutu temizler; tetikleyici zorlar). Diğer kuralları (kimlik, kişisel alan) korur.
            migrationBuilder.Sql(@"
CREATE OR REPLACE FUNCTION hotel.guard_guests() RETURNS trigger AS $$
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
    IF NEW.anonymized_at IS NOT NULL AND (NEW.preferences_cipher IS NOT NULL OR NEW.notes_cipher IS NOT NULL OR NEW.vip_level <> 'None') THEN
        RAISE EXCEPTION 'hotel.guests: anonim misafirde tercih, not ve VIP seviyesi bulunamaz';
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
CREATE OR REPLACE FUNCTION hotel.guard_guests() RETURNS trigger AS $$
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
$$ LANGUAGE plpgsql;");

            migrationBuilder.DropCheckConstraint(
                name: "ck_guests_vip_level",
                schema: "hotel",
                table: "guests");

            migrationBuilder.DropColumn(
                name: "notes_cipher",
                schema: "hotel",
                table: "guests");

            migrationBuilder.DropColumn(
                name: "preferences_cipher",
                schema: "hotel",
                table: "guests");

            migrationBuilder.DropColumn(
                name: "vip_level",
                schema: "hotel",
                table: "guests");
        }
    }
}
