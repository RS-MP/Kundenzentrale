using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Rausoft.Erp.Data.Migrations
{
    /// <inheritdoc />
    public partial class Verkaufschancen : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "AbgeloestOdooId",
                table: "Aufgaben",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "VerkaufschanceId",
                table: "Aufgaben",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "VerkaufsStufen",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Reihenfolge = table.Column<int>(type: "int", nullable: false),
                    Aktiv = table.Column<bool>(type: "bit", nullable: false),
                    OdooId = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VerkaufsStufen", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Verkaufschancen",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Titel = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    KundeId = table.Column<int>(type: "int", nullable: true),
                    Firma = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    Kontakt = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    Email = table.Column<string>(type: "nvarchar(320)", maxLength: 320, nullable: true),
                    Telefon = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    StufeId = table.Column<int>(type: "int", nullable: false),
                    StufeSeit = table.Column<DateTime>(type: "datetime2", nullable: false),
                    VerkaeuferId = table.Column<int>(type: "int", nullable: true),
                    VerkaeuferName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    Status = table.Column<int>(type: "int", nullable: false),
                    VerlustGrund = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    AbgeschlossenAm = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Notiz = table.Column<string>(type: "nvarchar(max)", maxLength: 200, nullable: true),
                    AnfrageId = table.Column<int>(type: "int", nullable: true),
                    OdooLeadId = table.Column<int>(type: "int", nullable: true),
                    ErstelltAm = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ErstelltVonId = table.Column<int>(type: "int", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Verkaufschancen", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Verkaufschancen_Anfragen_AnfrageId",
                        column: x => x.AnfrageId,
                        principalTable: "Anfragen",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_Verkaufschancen_Kunden_KundeId",
                        column: x => x.KundeId,
                        principalTable: "Kunden",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Verkaufschancen_Mitarbeiter_ErstelltVonId",
                        column: x => x.ErstelltVonId,
                        principalTable: "Mitarbeiter",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Verkaufschancen_Mitarbeiter_VerkaeuferId",
                        column: x => x.VerkaeuferId,
                        principalTable: "Mitarbeiter",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Verkaufschancen_VerkaufsStufen_StufeId",
                        column: x => x.StufeId,
                        principalTable: "VerkaufsStufen",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "VerkaufschanceEreignisse",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    VerkaufschanceId = table.Column<int>(type: "int", nullable: false),
                    Zeitpunkt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    MitarbeiterId = table.Column<int>(type: "int", nullable: true),
                    Text = table.Column<string>(type: "nvarchar(max)", maxLength: 200, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VerkaufschanceEreignisse", x => x.Id);
                    table.ForeignKey(
                        name: "FK_VerkaufschanceEreignisse_Mitarbeiter_MitarbeiterId",
                        column: x => x.MitarbeiterId,
                        principalTable: "Mitarbeiter",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_VerkaufschanceEreignisse_Verkaufschancen_VerkaufschanceId",
                        column: x => x.VerkaufschanceId,
                        principalTable: "Verkaufschancen",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Aufgaben_AbgeloestOdooId",
                table: "Aufgaben",
                column: "AbgeloestOdooId",
                filter: "[AbgeloestOdooId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Aufgaben_VerkaufschanceId",
                table: "Aufgaben",
                column: "VerkaufschanceId",
                filter: "[VerkaufschanceId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_VerkaufschanceEreignisse_MitarbeiterId",
                table: "VerkaufschanceEreignisse",
                column: "MitarbeiterId");

            migrationBuilder.CreateIndex(
                name: "IX_VerkaufschanceEreignisse_VerkaufschanceId_Zeitpunkt",
                table: "VerkaufschanceEreignisse",
                columns: new[] { "VerkaufschanceId", "Zeitpunkt" });

            migrationBuilder.CreateIndex(
                name: "IX_Verkaufschancen_AnfrageId",
                table: "Verkaufschancen",
                column: "AnfrageId",
                unique: true,
                filter: "[AnfrageId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Verkaufschancen_ErstelltVonId",
                table: "Verkaufschancen",
                column: "ErstelltVonId");

            migrationBuilder.CreateIndex(
                name: "IX_Verkaufschancen_KundeId",
                table: "Verkaufschancen",
                column: "KundeId");

            migrationBuilder.CreateIndex(
                name: "IX_Verkaufschancen_OdooLeadId",
                table: "Verkaufschancen",
                column: "OdooLeadId",
                unique: true,
                filter: "[OdooLeadId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Verkaufschancen_Status_StufeId",
                table: "Verkaufschancen",
                columns: new[] { "Status", "StufeId" });

            migrationBuilder.CreateIndex(
                name: "IX_Verkaufschancen_StufeId",
                table: "Verkaufschancen",
                column: "StufeId");

            migrationBuilder.CreateIndex(
                name: "IX_Verkaufschancen_VerkaeuferId",
                table: "Verkaufschancen",
                column: "VerkaeuferId");

            migrationBuilder.CreateIndex(
                name: "IX_VerkaufsStufen_OdooId",
                table: "VerkaufsStufen",
                column: "OdooId",
                unique: true,
                filter: "[OdooId] IS NOT NULL");

            migrationBuilder.AddForeignKey(
                name: "FK_Aufgaben_Verkaufschancen_VerkaufschanceId",
                table: "Aufgaben",
                column: "VerkaufschanceId",
                principalTable: "Verkaufschancen",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Aufgaben_Verkaufschancen_VerkaufschanceId",
                table: "Aufgaben");

            migrationBuilder.DropTable(
                name: "VerkaufschanceEreignisse");

            migrationBuilder.DropTable(
                name: "Verkaufschancen");

            migrationBuilder.DropTable(
                name: "VerkaufsStufen");

            migrationBuilder.DropIndex(
                name: "IX_Aufgaben_AbgeloestOdooId",
                table: "Aufgaben");

            migrationBuilder.DropIndex(
                name: "IX_Aufgaben_VerkaufschanceId",
                table: "Aufgaben");

            migrationBuilder.DropColumn(
                name: "AbgeloestOdooId",
                table: "Aufgaben");

            migrationBuilder.DropColumn(
                name: "VerkaufschanceId",
                table: "Aufgaben");
        }
    }
}
