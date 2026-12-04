using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Rausoft.Erp.Data.Migrations
{
    /// <inheritdoc />
    public partial class AufgabenVerlauf : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "NeuesFuerErstellerSeit",
                table: "Aufgaben",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "NeuesFuerZustaendigSeit",
                table: "Aufgaben",
                type: "datetime2",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "AufgabenEreignisse",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    AufgabeId = table.Column<int>(type: "int", nullable: false),
                    Zeitpunkt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    MitarbeiterId = table.Column<int>(type: "int", nullable: true),
                    Art = table.Column<int>(type: "int", nullable: false),
                    Text = table.Column<string>(type: "nvarchar(max)", maxLength: 200, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AufgabenEreignisse", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AufgabenEreignisse_Aufgaben_AufgabeId",
                        column: x => x.AufgabeId,
                        principalTable: "Aufgaben",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_AufgabenEreignisse_Mitarbeiter_MitarbeiterId",
                        column: x => x.MitarbeiterId,
                        principalTable: "Mitarbeiter",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AufgabenEreignisse_AufgabeId_Zeitpunkt",
                table: "AufgabenEreignisse",
                columns: new[] { "AufgabeId", "Zeitpunkt" });

            migrationBuilder.CreateIndex(
                name: "IX_AufgabenEreignisse_MitarbeiterId",
                table: "AufgabenEreignisse",
                column: "MitarbeiterId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AufgabenEreignisse");

            migrationBuilder.DropColumn(
                name: "NeuesFuerErstellerSeit",
                table: "Aufgaben");

            migrationBuilder.DropColumn(
                name: "NeuesFuerZustaendigSeit",
                table: "Aufgaben");
        }
    }
}
