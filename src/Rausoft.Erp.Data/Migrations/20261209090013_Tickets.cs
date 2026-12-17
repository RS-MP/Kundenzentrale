using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Rausoft.Erp.Data.Migrations
{
    /// <inheritdoc />
    public partial class Tickets : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "Wert",
                table: "Einstellungen",
                type: "nvarchar(4000)",
                maxLength: 4000,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(1000)",
                oldMaxLength: 1000);

            migrationBuilder.CreateTable(
                name: "Tickets",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Betreff = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    KundeId = table.Column<int>(type: "int", nullable: true),
                    AnsprechpartnerId = table.Column<int>(type: "int", nullable: true),
                    AbsenderAdresse = table.Column<string>(type: "nvarchar(254)", maxLength: 254, nullable: false),
                    AbsenderName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    ZustaendigId = table.Column<int>(type: "int", nullable: true),
                    ErstelltAm = table.Column<DateTime>(type: "datetime2", nullable: false),
                    LetzteNachrichtAm = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ErledigtAm = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ErledigtVonId = table.Column<int>(type: "int", nullable: true),
                    NeuesSeit = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Tickets", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Tickets_Kunden_KundeId",
                        column: x => x.KundeId,
                        principalTable: "Kunden",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_Tickets_Mitarbeiter_ZustaendigId",
                        column: x => x.ZustaendigId,
                        principalTable: "Mitarbeiter",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "TicketNachrichten",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TicketId = table.Column<int>(type: "int", nullable: false),
                    Art = table.Column<int>(type: "int", nullable: false),
                    Zeitpunkt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    MitarbeiterId = table.Column<int>(type: "int", nullable: true),
                    Von = table.Column<string>(type: "nvarchar(254)", maxLength: 254, nullable: true),
                    VonName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    An = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    Cc = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    Betreff = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    InhaltHtml = table.Column<string>(type: "nvarchar(max)", maxLength: 200, nullable: true),
                    InhaltText = table.Column<string>(type: "nvarchar(max)", maxLength: 200, nullable: true),
                    MessageId = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: true),
                    Automatisch = table.Column<bool>(type: "bit", nullable: false),
                    Hinweis = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TicketNachrichten", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TicketNachrichten_Mitarbeiter_MitarbeiterId",
                        column: x => x.MitarbeiterId,
                        principalTable: "Mitarbeiter",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_TicketNachrichten_Tickets_TicketId",
                        column: x => x.TicketId,
                        principalTable: "Tickets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "TicketAnhaenge",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TicketNachrichtId = table.Column<int>(type: "int", nullable: false),
                    Dateiname = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: false),
                    Groesse = table.Column<long>(type: "bigint", nullable: false),
                    ContentId = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: true),
                    Inhalt = table.Column<byte[]>(type: "varbinary(max)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TicketAnhaenge", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TicketAnhaenge_TicketNachrichten_TicketNachrichtId",
                        column: x => x.TicketNachrichtId,
                        principalTable: "TicketNachrichten",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_TicketAnhaenge_TicketNachrichtId",
                table: "TicketAnhaenge",
                column: "TicketNachrichtId");

            migrationBuilder.CreateIndex(
                name: "IX_TicketNachrichten_MessageId",
                table: "TicketNachrichten",
                column: "MessageId",
                unique: true,
                filter: "[MessageId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_TicketNachrichten_MitarbeiterId",
                table: "TicketNachrichten",
                column: "MitarbeiterId");

            migrationBuilder.CreateIndex(
                name: "IX_TicketNachrichten_TicketId_Zeitpunkt",
                table: "TicketNachrichten",
                columns: new[] { "TicketId", "Zeitpunkt" });

            migrationBuilder.CreateIndex(
                name: "IX_Tickets_KundeId",
                table: "Tickets",
                column: "KundeId");

            migrationBuilder.CreateIndex(
                name: "IX_Tickets_LetzteNachrichtAm",
                table: "Tickets",
                column: "LetzteNachrichtAm");

            migrationBuilder.CreateIndex(
                name: "IX_Tickets_Status_ZustaendigId",
                table: "Tickets",
                columns: new[] { "Status", "ZustaendigId" });

            migrationBuilder.CreateIndex(
                name: "IX_Tickets_ZustaendigId",
                table: "Tickets",
                column: "ZustaendigId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TicketAnhaenge");

            migrationBuilder.DropTable(
                name: "TicketNachrichten");

            migrationBuilder.DropTable(
                name: "Tickets");

            migrationBuilder.AlterColumn<string>(
                name: "Wert",
                table: "Einstellungen",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(4000)",
                oldMaxLength: 4000);
        }
    }
}
