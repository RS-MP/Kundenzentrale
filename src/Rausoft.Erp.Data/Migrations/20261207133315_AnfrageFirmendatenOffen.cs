using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Rausoft.Erp.Data.Migrations
{
    /// <inheritdoc />
    public partial class AnfrageFirmendatenOffen : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "FirmendatenFehlen",
                table: "AnfrageOdooAnlagen",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "FirmendatenGeprueftAm",
                table: "AnfrageOdooAnlagen",
                type: "datetime2",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "FirmendatenFehlen",
                table: "AnfrageOdooAnlagen");

            migrationBuilder.DropColumn(
                name: "FirmendatenGeprueftAm",
                table: "AnfrageOdooAnlagen");
        }
    }
}
