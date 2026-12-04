using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Rausoft.Erp.Data.Migrations
{
    /// <inheritdoc />
    public partial class Vertragspaket : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "AnlageZuVorlageId",
                table: "Vorlagen",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ProduktStichwort",
                table: "Vorlagen",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Regel",
                table: "Vorlagen",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateIndex(
                name: "IX_Vorlagen_AnlageZuVorlageId",
                table: "Vorlagen",
                column: "AnlageZuVorlageId");

            migrationBuilder.AddForeignKey(
                name: "FK_Vorlagen_Vorlagen_AnlageZuVorlageId",
                table: "Vorlagen",
                column: "AnlageZuVorlageId",
                principalTable: "Vorlagen",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Vorlagen_Vorlagen_AnlageZuVorlageId",
                table: "Vorlagen");

            migrationBuilder.DropIndex(
                name: "IX_Vorlagen_AnlageZuVorlageId",
                table: "Vorlagen");

            migrationBuilder.DropColumn(
                name: "AnlageZuVorlageId",
                table: "Vorlagen");

            migrationBuilder.DropColumn(
                name: "ProduktStichwort",
                table: "Vorlagen");

            migrationBuilder.DropColumn(
                name: "Regel",
                table: "Vorlagen");
        }
    }
}
