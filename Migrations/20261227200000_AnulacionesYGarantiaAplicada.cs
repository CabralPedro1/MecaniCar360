using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MecaniCar360.Migrations
{
    /// <inheritdoc />
    public partial class AnulacionesYGarantiaAplicada : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // No agrega columnas a Facturas ni a Pagos: sus dígitos verificadores siguen siendo válidos.
            migrationBuilder.DropIndex(name: "IX_Facturas_OrdenTrabajoId", table: "Facturas");
            migrationBuilder.CreateIndex(
                name: "IX_Facturas_OrdenTrabajoId",
                table: "Facturas",
                column: "OrdenTrabajoId",
                unique: true,
                filter: "[Estado] <> 2");

            migrationBuilder.CreateTable(
                name: "AnulacionesCobro",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    FacturaId = table.Column<int>(type: "int", nullable: false),
                    PagoId = table.Column<int>(type: "int", nullable: true),
                    Motivo = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    Fecha = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UsuarioId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AnulacionesCobro", x => x.Id);
                    table.ForeignKey("FK_AnulacionesCobro_Facturas_FacturaId", x => x.FacturaId, "Facturas", "Id", onDelete: ReferentialAction.Restrict);
                    table.ForeignKey("FK_AnulacionesCobro_Pagos_PagoId", x => x.PagoId, "Pagos", "Id", onDelete: ReferentialAction.Restrict);
                    table.ForeignKey("FK_AnulacionesCobro_Usuarios_UsuarioId", x => x.UsuarioId, "Usuarios", "Id", onDelete: ReferentialAction.Restrict);
                });
            migrationBuilder.CreateIndex(name: "IX_AnulacionesCobro_FacturaId", table: "AnulacionesCobro", column: "FacturaId");
            migrationBuilder.CreateIndex(name: "IX_AnulacionesCobro_PagoId", table: "AnulacionesCobro", column: "PagoId");
            migrationBuilder.CreateIndex(name: "IX_AnulacionesCobro_UsuarioId", table: "AnulacionesCobro", column: "UsuarioId");

            migrationBuilder.AddColumn<int>(name: "GarantiaAplicadaId", table: "IngresosVehiculo", type: "int", nullable: true);
            migrationBuilder.CreateIndex(name: "IX_IngresosVehiculo_GarantiaAplicadaId", table: "IngresosVehiculo", column: "GarantiaAplicadaId");
            migrationBuilder.AddForeignKey(
                name: "FK_IngresosVehiculo_Garantias_GarantiaAplicadaId",
                table: "IngresosVehiculo",
                column: "GarantiaAplicadaId",
                principalTable: "Garantias",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Si una orden ya tiene una factura anulada y otra vigente, el índice anterior no puede recrearse y la reversión falla sin perder datos.
            migrationBuilder.DropIndex(name: "IX_Facturas_OrdenTrabajoId", table: "Facturas");
            migrationBuilder.CreateIndex(name: "IX_Facturas_OrdenTrabajoId", table: "Facturas", column: "OrdenTrabajoId", unique: true);
            migrationBuilder.DropForeignKey(name: "FK_IngresosVehiculo_Garantias_GarantiaAplicadaId", table: "IngresosVehiculo");
            migrationBuilder.DropIndex(name: "IX_IngresosVehiculo_GarantiaAplicadaId", table: "IngresosVehiculo");
            migrationBuilder.DropColumn(name: "GarantiaAplicadaId", table: "IngresosVehiculo");
            migrationBuilder.DropTable(name: "AnulacionesCobro");
        }
    }
}
