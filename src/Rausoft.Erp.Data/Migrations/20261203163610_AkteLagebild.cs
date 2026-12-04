using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Rausoft.Erp.Data.Migrations
{
    /// <inheritdoc />
    public partial class AkteLagebild : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "AkteAnsicht",
                table: "Mitarbeiter",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "Zahlungslagen",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    KundeId = table.Column<int>(type: "int", nullable: false),
                    Rechnungen = table.Column<int>(type: "int", nullable: false),
                    AeltesteRechnung = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    AeltesteFaellig = table.Column<DateOnly>(type: "date", nullable: true),
                    GemahntAm = table.Column<DateOnly>(type: "date", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Zahlungslagen", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Zahlungslagen_Kunden_KundeId",
                        column: x => x.KundeId,
                        principalTable: "Kunden",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ZahlungswarnungAussetzungen",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    KundeId = table.Column<int>(type: "int", nullable: false),
                    Grund = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Bis = table.Column<DateOnly>(type: "date", nullable: true),
                    ErstelltAm = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ErstelltVonId = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ZahlungswarnungAussetzungen", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ZahlungswarnungAussetzungen_Kunden_KundeId",
                        column: x => x.KundeId,
                        principalTable: "Kunden",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ZahlungswarnungAussetzungen_Mitarbeiter_ErstelltVonId",
                        column: x => x.ErstelltVonId,
                        principalTable: "Mitarbeiter",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_Zahlungslagen_KundeId",
                table: "Zahlungslagen",
                column: "KundeId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ZahlungswarnungAussetzungen_ErstelltVonId",
                table: "ZahlungswarnungAussetzungen",
                column: "ErstelltVonId");

            migrationBuilder.CreateIndex(
                name: "IX_ZahlungswarnungAussetzungen_KundeId",
                table: "ZahlungswarnungAussetzungen",
                column: "KundeId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Zahlungslagen");

            migrationBuilder.DropTable(
                name: "ZahlungswarnungAussetzungen");

            migrationBuilder.DropColumn(
                name: "AkteAnsicht",
                table: "Mitarbeiter");
        }
    }
}
