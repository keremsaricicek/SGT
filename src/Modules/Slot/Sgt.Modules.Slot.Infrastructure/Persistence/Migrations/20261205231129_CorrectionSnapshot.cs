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
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "expires_at",
                schema: "slot",
                table: "state_corrections",
                type: "timestamp with time zone",
                nullable: false,
                defaultValue: new DateTimeOffset(new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)));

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
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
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
