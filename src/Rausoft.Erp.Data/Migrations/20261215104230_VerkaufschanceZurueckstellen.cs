using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Rausoft.Erp.Data.Migrations
{
    /// <inheritdoc />
    public partial class VerkaufschanceZurueckstellen : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "ZurueckgestelltBis",
                table: "Verkaufschancen",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ZurueckgestelltGrund",
                table: "Verkaufschancen",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ZurueckgestelltBis",
                table: "Verkaufschancen");

            migrationBuilder.DropColumn(
                name: "ZurueckgestelltGrund",
                table: "Verkaufschancen");
        }
    }
}
