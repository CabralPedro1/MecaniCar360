using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MecaniCar360.Migrations
{
    /// <inheritdoc />
    public partial class RecordatoriosAlCliente : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "MesesSinVolver",
                table: "ConfiguracionRecepcion",
                type: "int",
                nullable: false,
                defaultValue: 6);
            migrationBuilder.AddCheckConstraint(
                name: "CK_ConfiguracionRecepcion_MesesSinVolver",
                table: "ConfiguracionRecepcion",
                sql: "[MesesSinVolver] BETWEEN 0 AND 24");

            migrationBuilder.CreateTable(
                name: "RecordatoriosCliente",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Tipo = table.Column<int>(type: "int", nullable: false),
                    RecursoId = table.Column<int>(type: "int", nullable: false),
                    Referencia = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Numero = table.Column<int>(type: "int", nullable: false),
                    Fecha = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table => table.PrimaryKey("PK_RecordatoriosCliente", x => x.Id));
            // Aunque haya dos instancias de la aplicación, cada aviso sale una sola vez.
            migrationBuilder.CreateIndex(
                name: "IX_RecordatoriosCliente_Tipo_RecursoId_Referencia_Numero",
                table: "RecordatoriosCliente",
                columns: new[] { "Tipo", "RecursoId", "Referencia", "Numero" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "RecordatoriosCliente");
            migrationBuilder.DropCheckConstraint(name: "CK_ConfiguracionRecepcion_MesesSinVolver", table: "ConfiguracionRecepcion");
            migrationBuilder.DropColumn(name: "MesesSinVolver", table: "ConfiguracionRecepcion");
        }
    }
}
