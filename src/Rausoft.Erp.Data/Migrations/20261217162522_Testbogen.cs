using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Rausoft.Erp.Data.Migrations
{
    /// <inheritdoc />
    public partial class Testbogen : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Testboegen",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    MitarbeiterId = table.Column<int>(type: "int", nullable: false),
                    Testkunde = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    BegonnenAm = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Testboegen", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Testboegen_Mitarbeiter_MitarbeiterId",
                        column: x => x.MitarbeiterId,
                        principalTable: "Mitarbeiter",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "TestbogenEintraege",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TestbogenId = table.Column<int>(type: "int", nullable: false),
                    Schritt = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    Bemerkung = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true),
                    GeaendertAm = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ErledigtAm = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ErledigtVonId = table.Column<int>(type: "int", nullable: true),
                    Antwort = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TestbogenEintraege", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TestbogenEintraege_Mitarbeiter_ErledigtVonId",
                        column: x => x.ErledigtVonId,
                        principalTable: "Mitarbeiter",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_TestbogenEintraege_Testboegen_TestbogenId",
                        column: x => x.TestbogenId,
                        principalTable: "Testboegen",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "TestbogenBilder",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TestbogenEintragId = table.Column<int>(type: "int", nullable: false),
                    Dateiname = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: false),
                    Inhaltstyp = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    Groesse = table.Column<long>(type: "bigint", nullable: false),
                    Inhalt = table.Column<byte[]>(type: "varbinary(max)", nullable: false),
                    ErstelltAm = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TestbogenBilder", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TestbogenBilder_TestbogenEintraege_TestbogenEintragId",
                        column: x => x.TestbogenEintragId,
                        principalTable: "TestbogenEintraege",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Testboegen_MitarbeiterId",
                table: "Testboegen",
                column: "MitarbeiterId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TestbogenBilder_TestbogenEintragId",
                table: "TestbogenBilder",
                column: "TestbogenEintragId");

            migrationBuilder.CreateIndex(
                name: "IX_TestbogenEintraege_ErledigtVonId",
                table: "TestbogenEintraege",
                column: "ErledigtVonId");

            migrationBuilder.CreateIndex(
                name: "IX_TestbogenEintraege_TestbogenId_Schritt",
                table: "TestbogenEintraege",
                columns: new[] { "TestbogenId", "Schritt" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TestbogenBilder");

            migrationBuilder.DropTable(
                name: "TestbogenEintraege");

            migrationBuilder.DropTable(
                name: "Testboegen");
        }
    }
}
