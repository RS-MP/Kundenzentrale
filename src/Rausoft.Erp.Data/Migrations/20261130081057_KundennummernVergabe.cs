using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Rausoft.Erp.Data.Migrations
{
    /// <inheritdoc />
    public partial class KundennummernVergabe : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "KundennummerOdooHinweis",
                table: "Kunden",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "KundennummerOdooOffen",
                table: "Kunden",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTime>(
                name: "KundennummerVergebenAm",
                table: "Kunden",
                type: "datetime2",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "KundennummerOdooHinweis",
                table: "Kunden");

            migrationBuilder.DropColumn(
                name: "KundennummerOdooOffen",
                table: "Kunden");

            migrationBuilder.DropColumn(
                name: "KundennummerVergebenAm",
                table: "Kunden");
        }
    }
}
