using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Rausoft.Erp.Data.Migrations
{
    /// <inheritdoc />
    public partial class AboHistorie : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "Auftragsdatum",
                table: "Abos",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "OdooAboStatus",
                table: "Abos",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "OdooStatus",
                table: "Abos",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "UrsprungOdooId",
                table: "Abos",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "VorgaengerOdooId",
                table: "Abos",
                type: "int",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Auftragsdatum",
                table: "Abos");

            migrationBuilder.DropColumn(
                name: "OdooAboStatus",
                table: "Abos");

            migrationBuilder.DropColumn(
                name: "OdooStatus",
                table: "Abos");

            migrationBuilder.DropColumn(
                name: "UrsprungOdooId",
                table: "Abos");

            migrationBuilder.DropColumn(
                name: "VorgaengerOdooId",
                table: "Abos");
        }
    }
}
