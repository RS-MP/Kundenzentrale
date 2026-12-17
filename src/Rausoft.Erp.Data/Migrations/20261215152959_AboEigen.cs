using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Rausoft.Erp.Data.Migrations
{
    /// <inheritdoc />
    public partial class AboEigen : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "AboId",
                table: "Angebote",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Art",
                table: "Angebote",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTime>(
                name: "BestelltAm",
                table: "Angebote",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "AblaufGemeldetFuer",
                table: "Abos",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Bestellnummer",
                table: "Abos",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "BestellnummerDauerhaft",
                table: "Abos",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateOnly>(
                name: "BestellungPausiertBis",
                table: "Abos",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "ErneuerungGemeldetFuer",
                table: "Abos",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ErneuerungsAufgabeId",
                table: "Abos",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ErstelltAm",
                table: "Abos",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ErstelltVonId",
                table: "Abos",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FolgeBestellnummer",
                table: "Abos",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Kundenreferenz",
                table: "Abos",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Preisangabe",
                table: "Abos",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<bool>(
                name: "Probe",
                table: "Abos",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "Steuerfall",
                table: "Abos",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "VerkaeuferId",
                table: "Abos",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Verlaengerung",
                table: "Abos",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "ZahlungszielTage",
                table: "Abos",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "Beschreibung",
                table: "AboPositionen",
                type: "nvarchar(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "Einzelpreis",
                table: "AboPositionen",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "GueltigAb",
                table: "AboPositionen",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "GueltigBis",
                table: "AboPositionen",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "KatalogSchluessel",
                table: "AboPositionen",
                type: "nvarchar(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Reihenfolge",
                table: "AboPositionen",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "AboProtokolle",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    AboId = table.Column<int>(type: "int", nullable: false),
                    Zeitpunkt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    MitarbeiterId = table.Column<int>(type: "int", nullable: true),
                    Text = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AboProtokolle", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AboProtokolle_Abos_AboId",
                        column: x => x.AboId,
                        principalTable: "Abos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_AboProtokolle_Mitarbeiter_MitarbeiterId",
                        column: x => x.MitarbeiterId,
                        principalTable: "Mitarbeiter",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Angebote_AboId",
                table: "Angebote",
                column: "AboId",
                filter: "[AboId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Abos_ErneuerungsAufgabeId",
                table: "Abos",
                column: "ErneuerungsAufgabeId");

            migrationBuilder.CreateIndex(
                name: "IX_Abos_VerkaeuferId",
                table: "Abos",
                column: "VerkaeuferId");

            migrationBuilder.CreateIndex(
                name: "IX_AboProtokolle_AboId_Zeitpunkt",
                table: "AboProtokolle",
                columns: new[] { "AboId", "Zeitpunkt" });

            migrationBuilder.CreateIndex(
                name: "IX_AboProtokolle_MitarbeiterId",
                table: "AboProtokolle",
                column: "MitarbeiterId");

            migrationBuilder.AddForeignKey(
                name: "FK_Abos_Aufgaben_ErneuerungsAufgabeId",
                table: "Abos",
                column: "ErneuerungsAufgabeId",
                principalTable: "Aufgaben",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_Abos_Mitarbeiter_VerkaeuferId",
                table: "Abos",
                column: "VerkaeuferId",
                principalTable: "Mitarbeiter",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Angebote_Abos_AboId",
                table: "Angebote",
                column: "AboId",
                principalTable: "Abos",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Abos_Aufgaben_ErneuerungsAufgabeId",
                table: "Abos");

            migrationBuilder.DropForeignKey(
                name: "FK_Abos_Mitarbeiter_VerkaeuferId",
                table: "Abos");

            migrationBuilder.DropForeignKey(
                name: "FK_Angebote_Abos_AboId",
                table: "Angebote");

            migrationBuilder.DropTable(
                name: "AboProtokolle");

            migrationBuilder.DropIndex(
                name: "IX_Angebote_AboId",
                table: "Angebote");

            migrationBuilder.DropIndex(
                name: "IX_Abos_ErneuerungsAufgabeId",
                table: "Abos");

            migrationBuilder.DropIndex(
                name: "IX_Abos_VerkaeuferId",
                table: "Abos");

            migrationBuilder.DropColumn(
                name: "AboId",
                table: "Angebote");

            migrationBuilder.DropColumn(
                name: "Art",
                table: "Angebote");

            migrationBuilder.DropColumn(
                name: "BestelltAm",
                table: "Angebote");

            migrationBuilder.DropColumn(
                name: "AblaufGemeldetFuer",
                table: "Abos");

            migrationBuilder.DropColumn(
                name: "Bestellnummer",
                table: "Abos");

            migrationBuilder.DropColumn(
                name: "BestellnummerDauerhaft",
                table: "Abos");

            migrationBuilder.DropColumn(
                name: "BestellungPausiertBis",
                table: "Abos");

            migrationBuilder.DropColumn(
                name: "ErneuerungGemeldetFuer",
                table: "Abos");

            migrationBuilder.DropColumn(
                name: "ErneuerungsAufgabeId",
                table: "Abos");

            migrationBuilder.DropColumn(
                name: "ErstelltAm",
                table: "Abos");

            migrationBuilder.DropColumn(
                name: "ErstelltVonId",
                table: "Abos");

            migrationBuilder.DropColumn(
                name: "FolgeBestellnummer",
                table: "Abos");

            migrationBuilder.DropColumn(
                name: "Kundenreferenz",
                table: "Abos");

            migrationBuilder.DropColumn(
                name: "Preisangabe",
                table: "Abos");

            migrationBuilder.DropColumn(
                name: "Probe",
                table: "Abos");

            migrationBuilder.DropColumn(
                name: "Steuerfall",
                table: "Abos");

            migrationBuilder.DropColumn(
                name: "VerkaeuferId",
                table: "Abos");

            migrationBuilder.DropColumn(
                name: "Verlaengerung",
                table: "Abos");

            migrationBuilder.DropColumn(
                name: "ZahlungszielTage",
                table: "Abos");

            migrationBuilder.DropColumn(
                name: "Beschreibung",
                table: "AboPositionen");

            migrationBuilder.DropColumn(
                name: "Einzelpreis",
                table: "AboPositionen");

            migrationBuilder.DropColumn(
                name: "GueltigAb",
                table: "AboPositionen");

            migrationBuilder.DropColumn(
                name: "GueltigBis",
                table: "AboPositionen");

            migrationBuilder.DropColumn(
                name: "KatalogSchluessel",
                table: "AboPositionen");

            migrationBuilder.DropColumn(
                name: "Reihenfolge",
                table: "AboPositionen");
        }
    }
}
