using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Rausoft.Erp.Data.Migrations
{
    /// <inheritdoc />
    public partial class AngebotProbeNr : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ProbeNr",
                table: "Angebote",
                type: "int",
                nullable: false,
                defaultValue: 0);

            // Bestehende Probe-Angebote behalten ihre bisherige Kennung
            migrationBuilder.Sql("UPDATE Angebote SET ProbeNr = Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ProbeNr",
                table: "Angebote");
        }
    }
}
