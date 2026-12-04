using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Rausoft.Erp.Data.Migrations
{
    /// <inheritdoc />
    public partial class MailKennung : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "MailKennung",
                table: "Aktivitaeten",
                type: "nvarchar(400)",
                maxLength: 400,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Aktivitaeten_KundeId_MailKennung",
                table: "Aktivitaeten",
                columns: new[] { "KundeId", "MailKennung" },
                unique: true,
                filter: "[MailKennung] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Aktivitaeten_KundeId_MailKennung",
                table: "Aktivitaeten");

            migrationBuilder.DropColumn(
                name: "MailKennung",
                table: "Aktivitaeten");
        }
    }
}
