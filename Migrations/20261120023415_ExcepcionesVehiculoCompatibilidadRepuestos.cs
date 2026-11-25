using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MecaniCar360.Migrations
{
    /// <inheritdoc />
    public partial class ExcepcionesVehiculoCompatibilidadRepuestos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<int>(
                name: "ModeloId",
                table: "Vehiculos",
                type: "int",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "int");

            migrationBuilder.AlterColumn<int>(
                name: "MarcaId",
                table: "Vehiculos",
                type: "int",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "int");

            migrationBuilder.AddColumn<string>(
                name: "MarcaManual",
                table: "Vehiculos",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ModeloManual",
                table: "Vehiculos",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "RepuestoModeloCompatible",
                columns: table => new
                {
                    RepuestoId = table.Column<int>(type: "int", nullable: false),
                    ModeloId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RepuestoModeloCompatible", x => new { x.RepuestoId, x.ModeloId });
                    table.ForeignKey(
                        name: "FK_RepuestoModeloCompatible_Modelos_ModeloId",
                        column: x => x.ModeloId,
                        principalTable: "Modelos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RepuestoModeloCompatible_Repuestos_RepuestoId",
                        column: x => x.RepuestoId,
                        principalTable: "Repuestos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_Vehiculos_ReferenciaCatalogoManual",
                table: "Vehiculos",
                sql: "([MarcaId] IS NOT NULL AND [MarcaManual] IS NULL AND (([ModeloId] IS NOT NULL AND [ModeloManual] IS NULL) OR ([ModeloId] IS NULL AND [ModeloManual] IS NOT NULL AND LEN(LTRIM(RTRIM([ModeloManual]))) > 0))) OR ([MarcaId] IS NULL AND [ModeloId] IS NULL AND [MarcaManual] IS NOT NULL AND LEN(LTRIM(RTRIM([MarcaManual]))) > 0 AND [ModeloManual] IS NOT NULL AND LEN(LTRIM(RTRIM([ModeloManual]))) > 0)");

            migrationBuilder.CreateIndex(
                name: "IX_RepuestoModeloCompatible_ModeloId",
                table: "RepuestoModeloCompatible",
                column: "ModeloId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // No borrar compatibilidades ni referencias manuales para volver al esquema anterior.
            migrationBuilder.Sql("IF EXISTS (SELECT 1 FROM [RepuestoModeloCompatible]) OR EXISTS (SELECT 1 FROM [Vehiculos] WHERE [MarcaId] IS NULL OR [ModeloId] IS NULL OR [MarcaManual] IS NOT NULL OR [ModeloManual] IS NOT NULL) THROW 51000, 'Reversion bloqueada: existen compatibilidades o referencias manuales. Revisar y preservar los datos antes de revertir.', 1;");
            migrationBuilder.DropTable(
                name: "RepuestoModeloCompatible");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Vehiculos_ReferenciaCatalogoManual",
                table: "Vehiculos");

            migrationBuilder.DropColumn(
                name: "MarcaManual",
                table: "Vehiculos");

            migrationBuilder.DropColumn(
                name: "ModeloManual",
                table: "Vehiculos");

            migrationBuilder.AlterColumn<int>(
                name: "ModeloId",
                table: "Vehiculos",
                type: "int",
                nullable: false,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true);

            migrationBuilder.AlterColumn<int>(
                name: "MarcaId",
                table: "Vehiculos",
                type: "int",
                nullable: false,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true);
        }
    }
}
