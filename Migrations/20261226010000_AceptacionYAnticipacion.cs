using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MecaniCar360.Migrations
{
    /// <inheritdoc />
    public partial class AceptacionYAnticipacion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Los turnos existentes quedan sin aceptación registrada: se confirma en la recepción.
            migrationBuilder.AddColumn<DateTime>(
                name: "ServicioAceptadoEl",
                table: "Turnos",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "DiasMaximosReserva",
                table: "ConfiguracionRecepcion",
                type: "int",
                nullable: false,
                defaultValue: 30);

            migrationBuilder.AddCheckConstraint(
                name: "CK_ConfiguracionRecepcion_DiasMaximos",
                table: "ConfiguracionRecepcion",
                sql: "[DiasMaximosReserva] BETWEEN 1 AND 365");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(name: "CK_ConfiguracionRecepcion_DiasMaximos", table: "ConfiguracionRecepcion");
            migrationBuilder.DropColumn(name: "DiasMaximosReserva", table: "ConfiguracionRecepcion");
            migrationBuilder.DropColumn(name: "ServicioAceptadoEl", table: "Turnos");
        }
    }
}
