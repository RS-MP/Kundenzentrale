using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Rausoft.Erp.Data.Migrations
{
    /// <inheritdoc />
    public partial class VerkaufschanceVorgang : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "VorgangId",
                table: "Verkaufschancen",
                type: "int",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Verkaufschancen_VorgangId",
                table: "Verkaufschancen",
                column: "VorgangId");

            migrationBuilder.AddForeignKey(
                name: "FK_Verkaufschancen_Vorgaenge_VorgangId",
                table: "Verkaufschancen",
                column: "VorgangId",
                principalTable: "Vorgaenge",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Verkaufschancen_Vorgaenge_VorgangId",
                table: "Verkaufschancen");

            migrationBuilder.DropIndex(
                name: "IX_Verkaufschancen_VorgangId",
                table: "Verkaufschancen");

            migrationBuilder.DropColumn(
                name: "VorgangId",
                table: "Verkaufschancen");
        }
    }
}
