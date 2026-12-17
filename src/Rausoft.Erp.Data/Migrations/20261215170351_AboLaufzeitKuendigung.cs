using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Rausoft.Erp.Data.Migrations
{
    /// <inheritdoc />
    public partial class AboLaufzeitKuendigung : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "BeiAboEnde",
                table: "Vorgangstypen",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "LaufzeitMonate",
                table: "Angebote",
                type: "int",
                nullable: false,
                defaultValue: 12); // bestehende Angebote: die Regel, 12 Monate

            migrationBuilder.AddColumn<int>(
                name: "EndeVorgangId",
                table: "Abos",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "GekuendigtAm",
                table: "Abos",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "KuendigungGrund",
                table: "Abos",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Abos_EndeVorgangId",
                table: "Abos",
                column: "EndeVorgangId");

            migrationBuilder.AddForeignKey(
                name: "FK_Abos_Vorgaenge_EndeVorgangId",
                table: "Abos",
                column: "EndeVorgangId",
                principalTable: "Vorgaenge",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Abos_Vorgaenge_EndeVorgangId",
                table: "Abos");

            migrationBuilder.DropIndex(
                name: "IX_Abos_EndeVorgangId",
                table: "Abos");

            migrationBuilder.DropColumn(
                name: "BeiAboEnde",
                table: "Vorgangstypen");

            migrationBuilder.DropColumn(
                name: "LaufzeitMonate",
                table: "Angebote");

            migrationBuilder.DropColumn(
                name: "EndeVorgangId",
                table: "Abos");

            migrationBuilder.DropColumn(
                name: "GekuendigtAm",
                table: "Abos");

            migrationBuilder.DropColumn(
                name: "KuendigungGrund",
                table: "Abos");
        }
    }
}
