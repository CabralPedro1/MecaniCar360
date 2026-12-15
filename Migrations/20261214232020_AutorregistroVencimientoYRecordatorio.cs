using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MecaniCar360.Migrations
{
    /// <inheritdoc />
    public partial class AutorregistroVencimientoYRecordatorio : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_InvitacionesCliente_Vigencia",
                table: "InvitacionesCliente");

            migrationBuilder.CreateTable(
                name: "AutorregistrosCliente",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PersonaId = table.Column<int>(type: "int", nullable: false),
                    EmailNormalizado = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false, collation: "Latin1_General_100_CI_AS"),
                    FechaSolicitud = table.Column<DateTime>(type: "datetime2", nullable: false),
                    FechaVencimiento = table.Column<DateTime>(type: "datetime2", nullable: false),
                    FechaReservaRecordatorio = table.Column<DateTime>(type: "datetime2", nullable: true),
                    FechaRecordatorioEnviado = table.Column<DateTime>(type: "datetime2", nullable: true),
                    FechaCierre = table.Column<DateTime>(type: "datetime2", nullable: true),
                    MotivoCierre = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AutorregistrosCliente", x => x.Id);
                    table.CheckConstraint("CK_AutorregistrosCliente_Vencimiento", "[FechaVencimiento] > [FechaSolicitud]");
                    table.ForeignKey(
                        name: "FK_AutorregistrosCliente_Personas_PersonaId",
                        column: x => x.PersonaId,
                        principalTable: "Personas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_InvitacionesCliente_Vigencia",
                table: "InvitacionesCliente",
                sql: "[FechaExpiracion] > [FechaCreacion] AND [FechaExpiracion] <= DATEADD(hour, 48, [FechaCreacion])");

            migrationBuilder.CreateIndex(
                name: "IX_AutorregistrosCliente_EmailNormalizado",
                table: "AutorregistrosCliente",
                column: "EmailNormalizado",
                unique: true,
                filter: "[FechaCierre] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_AutorregistrosCliente_FechaCierre_FechaVencimiento",
                table: "AutorregistrosCliente",
                columns: new[] { "FechaCierre", "FechaVencimiento" });

            migrationBuilder.CreateIndex(
                name: "IX_AutorregistrosCliente_PersonaId",
                table: "AutorregistrosCliente",
                column: "PersonaId",
                unique: true,
                filter: "[FechaCierre] IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AutorregistrosCliente");

            migrationBuilder.DropCheckConstraint(
                name: "CK_InvitacionesCliente_Vigencia",
                table: "InvitacionesCliente");

            migrationBuilder.AddCheckConstraint(
                name: "CK_InvitacionesCliente_Vigencia",
                table: "InvitacionesCliente",
                sql: "[FechaExpiracion] = DATEADD(hour, 48, [FechaCreacion])");
        }
    }
}
