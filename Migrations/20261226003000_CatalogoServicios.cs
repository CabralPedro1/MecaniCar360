using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MecaniCar360.Migrations
{
    /// <inheritdoc />
    public partial class CatalogoServicios : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Servicios",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Nombre = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    Descripcion = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    Precio = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    Activo = table.Column<bool>(type: "bit", nullable: false),
                    FechaCreacion = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Servicios", x => x.Id);
                    table.CheckConstraint("CK_Servicios_Precio", "[Precio] > 0");
                });

            // Columnas opcionales: los turnos existentes quedan sin servicio asociado.
            migrationBuilder.AddColumn<int>(
                name: "ServicioId",
                table: "Turnos",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ServicioNombre",
                table: "Turnos",
                type: "nvarchar(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ServicioPrecio",
                table: "Turnos",
                type: "decimal(18,2)",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Servicios_Nombre",
                table: "Servicios",
                column: "Nombre",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Turnos_ServicioId",
                table: "Turnos",
                column: "ServicioId");

            migrationBuilder.AddForeignKey(
                name: "FK_Turnos_Servicios_ServicioId",
                table: "Turnos",
                column: "ServicioId",
                principalTable: "Servicios",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(name: "FK_Turnos_Servicios_ServicioId", table: "Turnos");
            migrationBuilder.DropIndex(name: "IX_Turnos_ServicioId", table: "Turnos");
            migrationBuilder.DropColumn(name: "ServicioId", table: "Turnos");
            migrationBuilder.DropColumn(name: "ServicioNombre", table: "Turnos");
            migrationBuilder.DropColumn(name: "ServicioPrecio", table: "Turnos");
            migrationBuilder.DropTable(name: "Servicios");
        }
    }
}
