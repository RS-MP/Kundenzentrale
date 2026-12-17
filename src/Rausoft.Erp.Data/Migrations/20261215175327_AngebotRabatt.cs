using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Rausoft.Erp.Data.Migrations
{
    /// <inheritdoc />
    public partial class AngebotRabatt : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "Rabatt",
                table: "AngebotPositionen",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "RabattMonate",
                table: "AngebotPositionen",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "RabattWert",
                table: "AngebotPositionen",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Rabatt",
                table: "AngebotPositionen");

            migrationBuilder.DropColumn(
                name: "RabattMonate",
                table: "AngebotPositionen");

            migrationBuilder.DropColumn(
                name: "RabattWert",
                table: "AngebotPositionen");
        }
    }
}
