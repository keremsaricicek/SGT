using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sgt.Modules.GamingFloor.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class TerminalDeviceKey : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "key_hash",
                schema: "gaming_floor",
                table: "casino_terminals",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                defaultValue: "");

            // Cihaz sırrı yalnız SHA-256 özeti (base64, 44 karakter) olarak saklanır; boş = anahtarsız eski kayıt (işlem yapamaz).
            migrationBuilder.Sql("ALTER TABLE gaming_floor.casino_terminals ADD CONSTRAINT ck_casino_terminals_key_hash CHECK (key_hash = '' OR char_length(key_hash) = 44);");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("ALTER TABLE gaming_floor.casino_terminals DROP CONSTRAINT IF EXISTS ck_casino_terminals_key_hash;");

            migrationBuilder.DropColumn(
                name: "key_hash",
                schema: "gaming_floor",
                table: "casino_terminals");
        }
    }
}
