using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MecaniCar360.Migrations
{
    /// <inheritdoc />
    public partial class CierreOrdenYMaterialRecuperable : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_MovimientosStock_TipoDatos",
                table: "MovimientosStock");

            migrationBuilder.AddColumn<bool>(
                name: "Recuperable",
                table: "Repuestos",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "CierresOrden",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    OrdenTrabajoId = table.Column<int>(type: "int", nullable: false),
                    EstadoAnterior = table.Column<int>(type: "int", nullable: false),
                    EstadoResultante = table.Column<int>(type: "int", nullable: false),
                    Resultado = table.Column<int>(type: "int", nullable: false),
                    Motivo = table.Column<int>(type: "int", nullable: false),
                    Detalle = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    UsuarioId = table.Column<int>(type: "int", nullable: false),
                    Fecha = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CierresOrden", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CierresOrden_OrdenesTrabajo_OrdenTrabajoId",
                        column: x => x.OrdenTrabajoId,
                        principalTable: "OrdenesTrabajo",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CierresOrden_Usuarios_UsuarioId",
                        column: x => x.UsuarioId,
                        principalTable: "Usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CierreOrdenItems",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    CierreOrdenId = table.Column<int>(type: "int", nullable: false),
                    PresupuestoVersionItemId = table.Column<int>(type: "int", nullable: false),
                    CantidadRealizada = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CierreOrdenItems", x => x.Id);
                    table.CheckConstraint("CK_CierreOrdenItems_Cantidad", "[CantidadRealizada] >= 0");
                    table.ForeignKey(
                        name: "FK_CierreOrdenItems_CierresOrden_CierreOrdenId",
                        column: x => x.CierreOrdenId,
                        principalTable: "CierresOrden",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CierreOrdenItems_PresupuestoVersionItems_PresupuestoVersionItemId",
                        column: x => x.PresupuestoVersionItemId,
                        principalTable: "PresupuestoVersionItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CierreOrdenMateriales",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    CierreOrdenId = table.Column<int>(type: "int", nullable: false),
                    RepuestoId = table.Column<int>(type: "int", nullable: false),
                    CantidadComprometida = table.Column<int>(type: "int", nullable: false),
                    CantidadUtilizada = table.Column<int>(type: "int", nullable: false),
                    CantidadReintegrada = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CierreOrdenMateriales", x => x.Id);
                    table.CheckConstraint("CK_CierreOrdenMateriales_Cantidades", "[CantidadComprometida] >= 0 AND [CantidadUtilizada] >= 0 AND [CantidadReintegrada] >= 0 AND [CantidadUtilizada] + [CantidadReintegrada] <= [CantidadComprometida]");
                    table.ForeignKey(
                        name: "FK_CierreOrdenMateriales_CierresOrden_CierreOrdenId",
                        column: x => x.CierreOrdenId,
                        principalTable: "CierresOrden",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CierreOrdenMateriales_Repuestos_RepuestoId",
                        column: x => x.RepuestoId,
                        principalTable: "Repuestos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_MovimientosStock_TipoDatos",
                table: "MovimientosStock",
                sql: "([Tipo] = 0 AND [Cantidad] > 0 AND [ProveedorRepuestoId] IS NOT NULL) OR ([Tipo] = 1 AND [Cantidad] < 0 AND [OrdenTrabajoId] IS NOT NULL) OR ([Tipo] = 2 AND [Cantidad] <> 0) OR ([Tipo] = 3 AND [Cantidad] > 0 AND [OrdenTrabajoId] IS NOT NULL)");

            migrationBuilder.CreateIndex(
                name: "IX_CierreOrdenItems_CierreOrdenId_PresupuestoVersionItemId",
                table: "CierreOrdenItems",
                columns: new[] { "CierreOrdenId", "PresupuestoVersionItemId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CierreOrdenItems_PresupuestoVersionItemId",
                table: "CierreOrdenItems",
                column: "PresupuestoVersionItemId");

            migrationBuilder.CreateIndex(
                name: "IX_CierreOrdenMateriales_CierreOrdenId_RepuestoId",
                table: "CierreOrdenMateriales",
                columns: new[] { "CierreOrdenId", "RepuestoId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CierreOrdenMateriales_RepuestoId",
                table: "CierreOrdenMateriales",
                column: "RepuestoId");

            migrationBuilder.CreateIndex(
                name: "IX_CierresOrden_OrdenTrabajoId",
                table: "CierresOrden",
                column: "OrdenTrabajoId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CierresOrden_UsuarioId",
                table: "CierresOrden",
                column: "UsuarioId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CierreOrdenItems");

            migrationBuilder.DropTable(
                name: "CierreOrdenMateriales");

            migrationBuilder.DropTable(
                name: "CierresOrden");

            migrationBuilder.DropCheckConstraint(
                name: "CK_MovimientosStock_TipoDatos",
                table: "MovimientosStock");

            migrationBuilder.DropColumn(
                name: "Recuperable",
                table: "Repuestos");

            migrationBuilder.AddCheckConstraint(
                name: "CK_MovimientosStock_TipoDatos",
                table: "MovimientosStock",
                sql: "([Tipo] = 0 AND [Cantidad] > 0 AND [ProveedorRepuestoId] IS NOT NULL) OR ([Tipo] = 1 AND [Cantidad] < 0 AND [OrdenTrabajoId] IS NOT NULL) OR ([Tipo] = 2 AND [Cantidad] <> 0)");
        }
    }
}
