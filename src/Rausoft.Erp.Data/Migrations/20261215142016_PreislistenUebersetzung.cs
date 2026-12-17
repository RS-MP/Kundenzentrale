using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Rausoft.Erp.Data.Migrations
{
    /// <inheritdoc />
    public partial class PreislistenUebersetzung : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "PreislistenUebersetzungen",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Schluessel = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    Deutsch = table.Column<string>(type: "nvarchar(max)", maxLength: 200, nullable: false),
                    Englisch = table.Column<string>(type: "nvarchar(max)", maxLength: 200, nullable: false),
                    GeaendertAm = table.Column<DateTime>(type: "datetime2", nullable: false),
                    GeaendertVonId = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PreislistenUebersetzungen", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PreislistenUebersetzungen_Mitarbeiter_GeaendertVonId",
                        column: x => x.GeaendertVonId,
                        principalTable: "Mitarbeiter",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PreislistenUebersetzungen_GeaendertVonId",
                table: "PreislistenUebersetzungen",
                column: "GeaendertVonId");

            migrationBuilder.CreateIndex(
                name: "IX_PreislistenUebersetzungen_Schluessel",
                table: "PreislistenUebersetzungen",
                column: "Schluessel",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PreislistenUebersetzungen");
        }
    }
}
