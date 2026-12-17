using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Rausoft.Erp.Data.Migrations
{
    /// <inheritdoc />
    public partial class Rechnungslauf : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "EinmaligBerechnet",
                table: "Angebote",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateOnly>(
                name: "AbgerechnetBis",
                table: "Abos",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "AbgerechnetBis",
                table: "AboPositionen",
                type: "date",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "Rechnungslaeufe",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Stichtag = table.Column<DateOnly>(type: "date", nullable: false),
                    ErstelltAm = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ErstelltVonId = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Rechnungslaeufe", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Rechnungslaeufe_Mitarbeiter_ErstelltVonId",
                        column: x => x.ErstelltVonId,
                        principalTable: "Mitarbeiter",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Rechnungen",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Nummer = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true),
                    ProbeNr = table.Column<int>(type: "int", nullable: false),
                    RechnungslaufId = table.Column<int>(type: "int", nullable: false),
                    KundeId = table.Column<int>(type: "int", nullable: false),
                    AboId = table.Column<int>(type: "int", nullable: true),
                    AboNummer = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    Rechnungsdatum = table.Column<DateOnly>(type: "date", nullable: false),
                    LeistungVon = table.Column<DateOnly>(type: "date", nullable: true),
                    LeistungBis = table.Column<DateOnly>(type: "date", nullable: true),
                    Bestellnummer = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Kundenreferenz = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Steuerfall = table.Column<int>(type: "int", nullable: false),
                    ZahlungszielTage = table.Column<int>(type: "int", nullable: false),
                    Netto = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    SteuerProzent = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: false),
                    Steuer = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Brutto = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    NeuerZeitraum = table.Column<bool>(type: "bit", nullable: false),
                    VorherNaechsteVerlaengerung = table.Column<DateOnly>(type: "date", nullable: true),
                    VorherAbgerechnetBis = table.Column<DateOnly>(type: "date", nullable: true),
                    VorherBestellnummer = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    VorherFolgeBestellnummer = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Rechnungen", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Rechnungen_Abos_AboId",
                        column: x => x.AboId,
                        principalTable: "Abos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Rechnungen_Kunden_KundeId",
                        column: x => x.KundeId,
                        principalTable: "Kunden",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Rechnungen_Rechnungslaeufe_RechnungslaufId",
                        column: x => x.RechnungslaufId,
                        principalTable: "Rechnungslaeufe",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "RechnungPositionen",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    RechnungId = table.Column<int>(type: "int", nullable: false),
                    Reihenfolge = table.Column<int>(type: "int", nullable: false),
                    Art = table.Column<int>(type: "int", nullable: false),
                    Bezeichnung = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    Beschreibung = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    Menge = table.Column<decimal>(type: "decimal(9,2)", precision: 9, scale: 2, nullable: false),
                    Einzelpreis = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Preisangabe = table.Column<int>(type: "int", nullable: false),
                    Monate = table.Column<int>(type: "int", nullable: true),
                    Von = table.Column<DateOnly>(type: "date", nullable: true),
                    Bis = table.Column<DateOnly>(type: "date", nullable: true),
                    Betrag = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    AboPositionId = table.Column<int>(type: "int", nullable: true),
                    VorherAbgerechnetBis = table.Column<DateOnly>(type: "date", nullable: true),
                    AngebotId = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RechnungPositionen", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RechnungPositionen_Rechnungen_RechnungId",
                        column: x => x.RechnungId,
                        principalTable: "Rechnungen",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Rechnungen_AboId",
                table: "Rechnungen",
                column: "AboId");

            migrationBuilder.CreateIndex(
                name: "IX_Rechnungen_KundeId",
                table: "Rechnungen",
                column: "KundeId");

            migrationBuilder.CreateIndex(
                name: "IX_Rechnungen_Nummer",
                table: "Rechnungen",
                column: "Nummer",
                unique: true,
                filter: "[Nummer] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Rechnungen_RechnungslaufId",
                table: "Rechnungen",
                column: "RechnungslaufId");

            migrationBuilder.CreateIndex(
                name: "IX_RechnungPositionen_RechnungId",
                table: "RechnungPositionen",
                column: "RechnungId");

            migrationBuilder.CreateIndex(
                name: "IX_Rechnungslaeufe_ErstelltVonId",
                table: "Rechnungslaeufe",
                column: "ErstelltVonId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "RechnungPositionen");

            migrationBuilder.DropTable(
                name: "Rechnungen");

            migrationBuilder.DropTable(
                name: "Rechnungslaeufe");

            migrationBuilder.DropColumn(
                name: "EinmaligBerechnet",
                table: "Angebote");

            migrationBuilder.DropColumn(
                name: "AbgerechnetBis",
                table: "Abos");

            migrationBuilder.DropColumn(
                name: "AbgerechnetBis",
                table: "AboPositionen");
        }
    }
}
