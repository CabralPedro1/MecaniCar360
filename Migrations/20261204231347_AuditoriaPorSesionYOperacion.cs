using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MecaniCar360.Migrations
{
    /// <inheritdoc />
    public partial class AuditoriaPorSesionYOperacion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "FechaUtc",
                table: "Auditorias",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Resultado",
                table: "Auditorias",
                type: "nvarchar(24)",
                maxLength: 24,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SesionAuditoriaId",
                table: "Auditorias",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "SesionesAuditoria",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UsuarioId = table.Column<int>(type: "int", nullable: false),
                    RolesInicio = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    InicioUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CierreUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    MotivoCierre = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: true),
                    DVH = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SesionesAuditoria", x => x.Id);
                    table.UniqueConstraint("AK_SesionesAuditoria_Id_UsuarioId", x => new { x.Id, x.UsuarioId });
                    table.CheckConstraint("CK_SesionesAuditoria_Cierre", "([CierreUtc] IS NULL AND [MotivoCierre] IS NULL) OR ([CierreUtc] IS NOT NULL AND [CierreUtc] >= [InicioUtc] AND [MotivoCierre] IS NOT NULL)");
                    table.CheckConstraint("CK_SesionesAuditoria_DVH", "[DVH] IS NULL OR (DATALENGTH([DVH]) = 64 AND [DVH] COLLATE Latin1_General_100_BIN2 NOT LIKE '%[^0-9A-F]%')");
                    table.ForeignKey(
                        name: "FK_SesionesAuditoria_Usuarios_UsuarioId",
                        column: x => x.UsuarioId,
                        principalTable: "Usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Auditorias_Accion_FechaUtc_Id",
                table: "Auditorias",
                columns: new[] { "Accion", "FechaUtc", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_Auditorias_SesionAuditoriaId_FechaUtc_Id",
                table: "Auditorias",
                columns: new[] { "SesionAuditoriaId", "FechaUtc", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_Auditorias_SesionAuditoriaId_UsuarioId",
                table: "Auditorias",
                columns: new[] { "SesionAuditoriaId", "UsuarioId" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_Auditorias_Resultado",
                table: "Auditorias",
                sql: "[Resultado] IS NULL OR [Resultado] IN ('Exito','Rechazado','Fallo')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Auditorias_Sesion",
                table: "Auditorias",
                sql: "[SesionAuditoriaId] IS NULL OR ([UsuarioId] IS NOT NULL AND [FechaUtc] IS NOT NULL)");

            migrationBuilder.CreateIndex(
                name: "IX_SesionesAuditoria_UsuarioId_InicioUtc",
                table: "SesionesAuditoria",
                columns: new[] { "UsuarioId", "InicioUtc" });

            migrationBuilder.AddForeignKey(
                name: "FK_Auditorias_SesionesAuditoria_SesionAuditoriaId_UsuarioId",
                table: "Auditorias",
                columns: new[] { "SesionAuditoriaId", "UsuarioId" },
                principalTable: "SesionesAuditoria",
                principalColumns: new[] { "Id", "UsuarioId" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // No perder sesiones/metadatos ni deshacer una transición DVH/DVV ya confirmada.
            migrationBuilder.Sql(@"
IF EXISTS (SELECT 1 FROM [SesionesAuditoria])
 OR EXISTS (SELECT 1 FROM [Auditorias] WHERE [FechaUtc] IS NOT NULL OR [Resultado] IS NOT NULL OR [SesionAuditoriaId] IS NOT NULL)
 OR EXISTS (SELECT 1 FROM [DigitosVerificadoresVerticales] WHERE [NombreEntidad] = N'SesionesAuditoria')
    THROW 51000, 'Reversion de auditoria rechazada: conservar datos y restaurar un respaldo verificado mediante un procedimiento autorizado.', 1;");
            migrationBuilder.DropForeignKey(
                name: "FK_Auditorias_SesionesAuditoria_SesionAuditoriaId_UsuarioId",
                table: "Auditorias");

            migrationBuilder.DropTable(
                name: "SesionesAuditoria");

            migrationBuilder.DropIndex(
                name: "IX_Auditorias_Accion_FechaUtc_Id",
                table: "Auditorias");

            migrationBuilder.DropIndex(
                name: "IX_Auditorias_SesionAuditoriaId_FechaUtc_Id",
                table: "Auditorias");

            migrationBuilder.DropIndex(
                name: "IX_Auditorias_SesionAuditoriaId_UsuarioId",
                table: "Auditorias");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Auditorias_Resultado",
                table: "Auditorias");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Auditorias_Sesion",
                table: "Auditorias");

            migrationBuilder.DropColumn(
                name: "FechaUtc",
                table: "Auditorias");

            migrationBuilder.DropColumn(
                name: "Resultado",
                table: "Auditorias");

            migrationBuilder.DropColumn(
                name: "SesionAuditoriaId",
                table: "Auditorias");
        }
    }
}
