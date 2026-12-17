using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Rausoft.Erp.Data.Migrations
{
    /// <inheritdoc />
    public partial class Belege : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<int>(
                name: "RechnungslaufId",
                table: "Rechnungen",
                type: "int",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "int");

            migrationBuilder.AddColumn<int>(
                name: "Art",
                table: "Rechnungen",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "BezugRechnungId",
                table: "Rechnungen",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ErstelltAm",
                table: "Rechnungen",
                type: "datetime2",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified));

            migrationBuilder.AddColumn<DateTime>(
                name: "FestgeschriebenAm",
                table: "Rechnungen",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "FestgeschriebenVonId",
                table: "Rechnungen",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Grund",
                table: "Rechnungen",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Sprache",
                table: "Rechnungen",
                type: "nvarchar(5)",
                maxLength: 5,
                nullable: false,
                defaultValue: "de");

            migrationBuilder.AddColumn<string>(
                name: "Bestellnummer",
                table: "Angebote",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Rechnungen_BezugRechnungId",
                table: "Rechnungen",
                column: "BezugRechnungId");

            migrationBuilder.CreateIndex(
                name: "IX_Rechnungen_FestgeschriebenVonId",
                table: "Rechnungen",
                column: "FestgeschriebenVonId");

            migrationBuilder.AddForeignKey(
                name: "FK_Rechnungen_Mitarbeiter_FestgeschriebenVonId",
                table: "Rechnungen",
                column: "FestgeschriebenVonId",
                principalTable: "Mitarbeiter",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Rechnungen_Rechnungen_BezugRechnungId",
                table: "Rechnungen",
                column: "BezugRechnungId",
                principalTable: "Rechnungen",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Rechnungen_Mitarbeiter_FestgeschriebenVonId",
                table: "Rechnungen");

            migrationBuilder.DropForeignKey(
                name: "FK_Rechnungen_Rechnungen_BezugRechnungId",
                table: "Rechnungen");

            migrationBuilder.DropIndex(
                name: "IX_Rechnungen_BezugRechnungId",
                table: "Rechnungen");

            migrationBuilder.DropIndex(
                name: "IX_Rechnungen_FestgeschriebenVonId",
                table: "Rechnungen");

            migrationBuilder.DropColumn(
                name: "Art",
                table: "Rechnungen");

            migrationBuilder.DropColumn(
                name: "BezugRechnungId",
                table: "Rechnungen");

            migrationBuilder.DropColumn(
                name: "ErstelltAm",
                table: "Rechnungen");

            migrationBuilder.DropColumn(
                name: "FestgeschriebenAm",
                table: "Rechnungen");

            migrationBuilder.DropColumn(
                name: "FestgeschriebenVonId",
                table: "Rechnungen");

            migrationBuilder.DropColumn(
                name: "Grund",
                table: "Rechnungen");

            migrationBuilder.DropColumn(
                name: "Sprache",
                table: "Rechnungen");

            migrationBuilder.DropColumn(
                name: "Bestellnummer",
                table: "Angebote");

            migrationBuilder.AlterColumn<int>(
                name: "RechnungslaufId",
                table: "Rechnungen",
                type: "int",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true);
        }
    }
}
