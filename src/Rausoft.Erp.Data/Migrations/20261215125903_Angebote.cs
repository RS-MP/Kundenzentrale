using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Rausoft.Erp.Data.Migrations
{
    /// <inheritdoc />
    public partial class Angebote : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Angebote",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Nummer = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true),
                    KundeId = table.Column<int>(type: "int", nullable: false),
                    VerkaufschanceId = table.Column<int>(type: "int", nullable: true),
                    Sprache = table.Column<string>(type: "nvarchar(5)", maxLength: 5, nullable: false),
                    Angebotsdatum = table.Column<DateOnly>(type: "date", nullable: false),
                    GueltigBis = table.Column<DateOnly>(type: "date", nullable: false),
                    VerkaeuferId = table.Column<int>(type: "int", nullable: true),
                    Kundenreferenz = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    ZahlungszielTage = table.Column<int>(type: "int", nullable: false),
                    Steuerfall = table.Column<int>(type: "int", nullable: false),
                    Preisangabe = table.Column<int>(type: "int", nullable: false),
                    MitNachschaltseiten = table.Column<bool>(type: "bit", nullable: false),
                    Text = table.Column<string>(type: "nvarchar(max)", maxLength: 200, nullable: true),
                    PreislistenVersion = table.Column<int>(type: "int", nullable: true),
                    ErstelltAm = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ErstelltVonId = table.Column<int>(type: "int", nullable: true),
                    GeaendertAm = table.Column<DateTime>(type: "datetime2", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Angebote", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Angebote_Kunden_KundeId",
                        column: x => x.KundeId,
                        principalTable: "Kunden",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Angebote_Mitarbeiter_ErstelltVonId",
                        column: x => x.ErstelltVonId,
                        principalTable: "Mitarbeiter",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Angebote_Mitarbeiter_VerkaeuferId",
                        column: x => x.VerkaeuferId,
                        principalTable: "Mitarbeiter",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Angebote_Verkaufschancen_VerkaufschanceId",
                        column: x => x.VerkaufschanceId,
                        principalTable: "Verkaufschancen",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "AngebotPositionen",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    AngebotId = table.Column<int>(type: "int", nullable: false),
                    Reihenfolge = table.Column<int>(type: "int", nullable: false),
                    KatalogSchluessel = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    Bezeichnung = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    Beschreibung = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    Menge = table.Column<decimal>(type: "decimal(9,2)", precision: 9, scale: 2, nullable: false),
                    Einzelpreis = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Einmalig = table.Column<bool>(type: "bit", nullable: false),
                    BefristetMonate = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AngebotPositionen", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AngebotPositionen_Angebote_AngebotId",
                        column: x => x.AngebotId,
                        principalTable: "Angebote",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Angebote_ErstelltVonId",
                table: "Angebote",
                column: "ErstelltVonId");

            migrationBuilder.CreateIndex(
                name: "IX_Angebote_KundeId",
                table: "Angebote",
                column: "KundeId");

            migrationBuilder.CreateIndex(
                name: "IX_Angebote_Nummer",
                table: "Angebote",
                column: "Nummer",
                unique: true,
                filter: "[Nummer] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Angebote_VerkaeuferId",
                table: "Angebote",
                column: "VerkaeuferId");

            migrationBuilder.CreateIndex(
                name: "IX_Angebote_VerkaufschanceId",
                table: "Angebote",
                column: "VerkaufschanceId",
                filter: "[VerkaufschanceId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_AngebotPositionen_AngebotId",
                table: "AngebotPositionen",
                column: "AngebotId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AngebotPositionen");

            migrationBuilder.DropTable(
                name: "Angebote");
        }
    }
}
