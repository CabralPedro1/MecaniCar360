using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MecaniCar360.Migrations
{
    /// <inheritdoc />
    public partial class ConfigurarCuposRecepcion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ConfiguracionRecepcion",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false),
                    CupoDiario = table.Column<int>(type: "int", nullable: false),
                    ToleranciaMinutos = table.Column<int>(type: "int", nullable: false),
                    ZonaHoraria = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ConfiguracionRecepcion", x => x.Id);
                    table.CheckConstraint("CK_ConfiguracionRecepcion_Cupo", "[CupoDiario] >= 0");
                    table.CheckConstraint("CK_ConfiguracionRecepcion_Tolerancia", "[ToleranciaMinutos] BETWEEN 0 AND 1440");
                    table.CheckConstraint("CK_ConfiguracionRecepcion_Unica", "[Id] = 1");
                });

            migrationBuilder.CreateTable(
                name: "CuposRecepcionFecha",
                columns: table => new
                {
                    Fecha = table.Column<DateTime>(type: "date", nullable: false),
                    Cupo = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CuposRecepcionFecha", x => x.Fecha);
                    table.CheckConstraint("CK_CuposRecepcionFecha_Cupo", "[Cupo] >= 0");
                });

            migrationBuilder.InsertData(
                table: "ConfiguracionRecepcion",
                columns: new[] { "Id", "CupoDiario", "ToleranciaMinutos", "ZonaHoraria" },
                values: new object[] { 1, 24, 30, "Argentina Standard Time" });

            migrationBuilder.CreateIndex(
                name: "IX_Turnos_FechaInicio_Estado",
                table: "Turnos",
                columns: new[] { "FechaInicio", "Estado" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ConfiguracionRecepcion");

            migrationBuilder.DropTable(
                name: "CuposRecepcionFecha");

            migrationBuilder.DropIndex(
                name: "IX_Turnos_FechaInicio_Estado",
                table: "Turnos");
        }
    }
}
