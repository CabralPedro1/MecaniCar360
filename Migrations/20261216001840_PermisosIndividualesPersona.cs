using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MecaniCar360.Migrations
{
    /// <inheritdoc />
    public partial class PermisosIndividualesPersona : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "PersonaPatentes",
                columns: table => new
                {
                    PersonaId = table.Column<int>(type: "int", nullable: false),
                    PatenteId = table.Column<int>(type: "int", nullable: false),
                    Efecto = table.Column<byte>(type: "tinyint", nullable: false),
                    Motivo = table.Column<string>(type: "nvarchar(250)", maxLength: 250, nullable: false),
                    FechaUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: false),
                    OtorgadoPorUsuarioId = table.Column<int>(type: "int", nullable: false),
                    DVH = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PersonaPatentes", x => new { x.PersonaId, x.PatenteId });
                    table.CheckConstraint("CK_PersonaPatentes_DVH", "[DVH] IS NULL OR (DATALENGTH([DVH]) = 64 AND [DVH] COLLATE Latin1_General_100_BIN2 NOT LIKE '%[^0-9A-F]%')");
                    table.CheckConstraint("CK_PersonaPatentes_Efecto", "[Efecto] IN (1, 2)");
                    table.CheckConstraint("CK_PersonaPatentes_Motivo", "LEN(LTRIM(RTRIM([Motivo]))) >= 10");
                    table.ForeignKey(
                        name: "FK_PersonaPatentes_Patentes_PatenteId",
                        column: x => x.PatenteId,
                        principalTable: "Patentes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PersonaPatentes_Personas_PersonaId",
                        column: x => x.PersonaId,
                        principalTable: "Personas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PersonaPatentes_Usuarios_OtorgadoPorUsuarioId",
                        column: x => x.OtorgadoPorUsuarioId,
                        principalTable: "Usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PersonaPatentes_OtorgadoPorUsuarioId",
                table: "PersonaPatentes",
                column: "OtorgadoPorUsuarioId");

            migrationBuilder.CreateIndex(
                name: "IX_PersonaPatentes_PatenteId",
                table: "PersonaPatentes",
                column: "PatenteId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // No deshacer una transición DVH/DVV confirmada ni descartar excepciones individuales auditadas.
            migrationBuilder.Sql(@"
IF EXISTS (SELECT 1 FROM [DigitosVerificadoresVerticales] WHERE [NombreEntidad] = N'PersonaPatentes')
    THROW 51002, 'Reversion de permisos individuales rechazada: ya existe la linea base DVV de PersonaPatentes. Restaurar un respaldo verificado mediante un procedimiento autorizado.', 1;
IF EXISTS (SELECT 1 FROM [PersonaPatentes])
    THROW 51003, 'Reversion de permisos individuales rechazada: existen excepciones individuales registradas.', 1;");

            migrationBuilder.DropTable(
                name: "PersonaPatentes");
        }
    }
}
