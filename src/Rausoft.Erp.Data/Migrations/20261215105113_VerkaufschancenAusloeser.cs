using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Rausoft.Erp.Data.Migrations
{
    /// <inheritdoc />
    public partial class VerkaufschancenAusloeser : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "BeiAngebot",
                table: "VerkaufsStufen",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "VerkaufsStufeId",
                table: "Textbausteine",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "VerkaufschanceId",
                table: "Ausgangsmails",
                type: "int",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Textbausteine_VerkaufsStufeId",
                table: "Textbausteine",
                column: "VerkaufsStufeId");

            migrationBuilder.CreateIndex(
                name: "IX_Ausgangsmails_VerkaufschanceId",
                table: "Ausgangsmails",
                column: "VerkaufschanceId",
                filter: "[VerkaufschanceId] IS NOT NULL");

            migrationBuilder.AddForeignKey(
                name: "FK_Textbausteine_VerkaufsStufen_VerkaufsStufeId",
                table: "Textbausteine",
                column: "VerkaufsStufeId",
                principalTable: "VerkaufsStufen",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Textbausteine_VerkaufsStufen_VerkaufsStufeId",
                table: "Textbausteine");

            migrationBuilder.DropIndex(
                name: "IX_Textbausteine_VerkaufsStufeId",
                table: "Textbausteine");

            migrationBuilder.DropIndex(
                name: "IX_Ausgangsmails_VerkaufschanceId",
                table: "Ausgangsmails");

            migrationBuilder.DropColumn(
                name: "BeiAngebot",
                table: "VerkaufsStufen");

            migrationBuilder.DropColumn(
                name: "VerkaufsStufeId",
                table: "Textbausteine");

            migrationBuilder.DropColumn(
                name: "VerkaufschanceId",
                table: "Ausgangsmails");
        }
    }
}
