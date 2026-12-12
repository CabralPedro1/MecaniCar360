using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MecaniCar360.Migrations
{
    /// <inheritdoc />
    public partial class RetirarIdentidadesExternasGoogle : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "IdentidadesExternas");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "IdentidadesExternas",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UsuarioId = table.Column<int>(type: "int", nullable: false),
                    FechaVinculacion = table.Column<DateTime>(type: "datetime2", nullable: false),
                    IdentificadorExterno = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: false, collation: "Latin1_General_100_BIN2"),
                    Proveedor = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IdentidadesExternas", x => x.Id);
                    table.CheckConstraint("CK_IdentidadesExternas_Identificador", "LEN(LTRIM(RTRIM([IdentificadorExterno]))) > 0");
                    table.CheckConstraint("CK_IdentidadesExternas_Proveedor", "[Proveedor] = 1");
                    table.ForeignKey(
                        name: "FK_IdentidadesExternas_Usuarios_UsuarioId",
                        column: x => x.UsuarioId,
                        principalTable: "Usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_IdentidadesExternas_Proveedor_IdentificadorExterno",
                table: "IdentidadesExternas",
                columns: new[] { "Proveedor", "IdentificadorExterno" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_IdentidadesExternas_UsuarioId_Proveedor",
                table: "IdentidadesExternas",
                columns: new[] { "UsuarioId", "Proveedor" },
                unique: true);
        }
    }
}
