using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MecaniCar360.Migrations
{
    /// <summary>
    /// Arregla lo que la migración anterior dejó a medias para los datos que ya existían:
    ///
    /// 1. Las facturas emitidas antes de los descuentos quedaron con Subtotal = 0 y el Total
    ///    intacto. Una factura sin descuento tiene subtotal igual al total, y eso es lo único
    ///    que se puede afirmar de ellas.
    /// 2. PagaCon y Cambio pasan a admitir nulo. Un pago anterior a esta versión no registra
    ///    con cuánto se abonó: un 0 ahí sería información inventada, y un nulo es la verdad.
    ///    Los ceros que escribió la migración anterior en pagos ya existentes se limpian.
    /// </summary>
    public partial class DatosHistoricosDeFacturasYPagos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<decimal>(
                name: "PagaCon",
                table: "Pagos",
                type: "decimal(18,2)",
                nullable: true,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,2)");

            migrationBuilder.AlterColumn<decimal>(
                name: "Cambio",
                table: "Pagos",
                type: "decimal(18,2)",
                nullable: true,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,2)");

            migrationBuilder.Sql(@"
UPDATE dbo.Facturas
   SET Subtotal = Total
 WHERE Subtotal = 0
   AND Total <> 0
   AND MontoDescuento = 0;");

            // Un pago real nunca tiene PagaCon = 0 con Monto > 0: ese cero lo puso el
            // valor por defecto de la columna, no el cajero.
            migrationBuilder.Sql(@"
UPDATE dbo.Pagos
   SET PagaCon = NULL,
       Cambio  = NULL
 WHERE PagaCon = 0
   AND Monto > 0;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<decimal>(
                name: "PagaCon",
                table: "Pagos",
                type: "decimal(18,2)",
                nullable: false,
                defaultValue: 0m,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,2)",
                oldNullable: true);

            migrationBuilder.AlterColumn<decimal>(
                name: "Cambio",
                table: "Pagos",
                type: "decimal(18,2)",
                nullable: false,
                defaultValue: 0m,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,2)",
                oldNullable: true);
        }
    }
}
