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
            // La contraseña por sí sola no acredita el correo. Mantener los bloqueos hasta el DROP.
            // PasswordHash es nvarchar: los 60 caracteres ASCII de BCrypt ocupan 120 bytes.
            migrationBuilder.Sql("""
                IF EXISTS (
                    SELECT 1
                    FROM [IdentidadesExternas] AS e WITH (HOLDLOCK)
                    JOIN [Usuarios] AS u WITH (HOLDLOCK) ON u.[Id] = e.[UsuarioId]
                    WHERE u.[PasswordHash] IS NULL
                       OR DATALENGTH(u.[PasswordHash]) <> 120
                       OR u.[PasswordHash] COLLATE Latin1_General_100_BIN2 NOT LIKE N'$2[aby]$[0-9][0-9]$%'
                       OR SUBSTRING(u.[PasswordHash], 5, 2) NOT BETWEEN N'04' AND N'31'
                       OR SUBSTRING(u.[PasswordHash], 8, 53) COLLATE Latin1_General_100_BIN2 LIKE N'%[^./A-Za-z0-9]%'
                       OR NOT EXISTS (
                           SELECT 1
                           FROM [InvitacionesCliente] AS i WITH (HOLDLOCK)
                           WHERE i.[PersonaId] = u.[PersonaId]
                             AND i.[EmailDestino] = u.[EmailLogin]
                             AND i.[FechaConsumida] IS NOT NULL
                       )
                )
                    THROW 51001, N'Retiro de Google bloqueado. Verifique la credencial local y la invitación consumida para el correo actual de cada cuenta vinculada.', 1;
                """);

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
