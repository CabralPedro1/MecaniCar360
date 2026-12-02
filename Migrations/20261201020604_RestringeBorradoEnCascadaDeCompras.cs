using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MecaniCar360.Migrations
{
    /// <inheritdoc />
    public partial class RestringeBorradoEnCascadaDeCompras : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_OrdenCompraItems_OrdenesCompra_OrdenCompraId",
                table: "OrdenCompraItems");

            migrationBuilder.DropForeignKey(
                name: "FK_OrdenCompraItems_Repuestos_RepuestoId",
                table: "OrdenCompraItems");

            migrationBuilder.DropForeignKey(
                name: "FK_OrdenesCompra_Proveedores_ProveedorId",
                table: "OrdenesCompra");

            migrationBuilder.DropForeignKey(
                name: "FK_OrdenesCompra_Usuarios_RegistradaPorUsuarioId",
                table: "OrdenesCompra");

            migrationBuilder.AddForeignKey(
                name: "FK_OrdenCompraItems_OrdenesCompra_OrdenCompraId",
                table: "OrdenCompraItems",
                column: "OrdenCompraId",
                principalTable: "OrdenesCompra",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_OrdenCompraItems_Repuestos_RepuestoId",
                table: "OrdenCompraItems",
                column: "RepuestoId",
                principalTable: "Repuestos",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_OrdenesCompra_Proveedores_ProveedorId",
                table: "OrdenesCompra",
                column: "ProveedorId",
                principalTable: "Proveedores",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_OrdenesCompra_Usuarios_RegistradaPorUsuarioId",
                table: "OrdenesCompra",
                column: "RegistradaPorUsuarioId",
                principalTable: "Usuarios",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_OrdenCompraItems_OrdenesCompra_OrdenCompraId",
                table: "OrdenCompraItems");

            migrationBuilder.DropForeignKey(
                name: "FK_OrdenCompraItems_Repuestos_RepuestoId",
                table: "OrdenCompraItems");

            migrationBuilder.DropForeignKey(
                name: "FK_OrdenesCompra_Proveedores_ProveedorId",
                table: "OrdenesCompra");

            migrationBuilder.DropForeignKey(
                name: "FK_OrdenesCompra_Usuarios_RegistradaPorUsuarioId",
                table: "OrdenesCompra");

            migrationBuilder.AddForeignKey(
                name: "FK_OrdenCompraItems_OrdenesCompra_OrdenCompraId",
                table: "OrdenCompraItems",
                column: "OrdenCompraId",
                principalTable: "OrdenesCompra",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_OrdenCompraItems_Repuestos_RepuestoId",
                table: "OrdenCompraItems",
                column: "RepuestoId",
                principalTable: "Repuestos",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_OrdenesCompra_Proveedores_ProveedorId",
                table: "OrdenesCompra",
                column: "ProveedorId",
                principalTable: "Proveedores",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_OrdenesCompra_Usuarios_RegistradaPorUsuarioId",
                table: "OrdenesCompra",
                column: "RegistradaPorUsuarioId",
                principalTable: "Usuarios",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
