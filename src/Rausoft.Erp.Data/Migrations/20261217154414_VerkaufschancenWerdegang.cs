using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Rausoft.Erp.Data.Migrations
{
    /// <inheritdoc />
    public partial class VerkaufschancenWerdegang : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "AufgabeArt",
                table: "VerkaufsStufen",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "AufgabeTage",
                table: "VerkaufsStufen",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "AufgabeTitel",
                table: "VerkaufsStufen",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EingangBetreff",
                table: "VerkaufsStufen",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "AngebotId",
                table: "VerkaufschanceEreignisse",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Art",
                table: "VerkaufschanceEreignisse",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "StufeId",
                table: "VerkaufschanceEreignisse",
                type: "int",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AufgabeArt",
                table: "VerkaufsStufen");

            migrationBuilder.DropColumn(
                name: "AufgabeTage",
                table: "VerkaufsStufen");

            migrationBuilder.DropColumn(
                name: "AufgabeTitel",
                table: "VerkaufsStufen");

            migrationBuilder.DropColumn(
                name: "EingangBetreff",
                table: "VerkaufsStufen");

            migrationBuilder.DropColumn(
                name: "AngebotId",
                table: "VerkaufschanceEreignisse");

            migrationBuilder.DropColumn(
                name: "Art",
                table: "VerkaufschanceEreignisse");

            migrationBuilder.DropColumn(
                name: "StufeId",
                table: "VerkaufschanceEreignisse");
        }
    }
}
