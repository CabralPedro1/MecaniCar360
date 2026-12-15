using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MecaniCar360.Migrations
{
    /// <inheritdoc />
    public partial class SeguridadCatalogoIntegridad : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "DVH",
                table: "RolFamilias",
                type: "varchar(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DVH",
                table: "Patentes",
                type: "varchar(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DVH",
                table: "Familias",
                type: "varchar(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DVH",
                table: "FamiliaPatentes",
                type: "varchar(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_RolFamilias_DVH",
                table: "RolFamilias",
                sql: "[DVH] IS NULL OR (DATALENGTH([DVH]) = 64 AND [DVH] COLLATE Latin1_General_100_BIN2 NOT LIKE '%[^0-9A-F]%')");

            migrationBuilder.CreateIndex(
                name: "IX_Roles_Nombre",
                table: "Roles",
                column: "Nombre",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Patentes_Nombre",
                table: "Patentes",
                column: "Nombre",
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_Patentes_DVH",
                table: "Patentes",
                sql: "[DVH] IS NULL OR (DATALENGTH([DVH]) = 64 AND [DVH] COLLATE Latin1_General_100_BIN2 NOT LIKE '%[^0-9A-F]%')");

            migrationBuilder.CreateIndex(
                name: "IX_Familias_Nombre",
                table: "Familias",
                column: "Nombre",
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_Familias_DVH",
                table: "Familias",
                sql: "[DVH] IS NULL OR (DATALENGTH([DVH]) = 64 AND [DVH] COLLATE Latin1_General_100_BIN2 NOT LIKE '%[^0-9A-F]%')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_FamiliaPatentes_DVH",
                table: "FamiliaPatentes",
                sql: "[DVH] IS NULL OR (DATALENGTH([DVH]) = 64 AND [DVH] COLLATE Latin1_General_100_BIN2 NOT LIKE '%[^0-9A-F]%')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_RolFamilias_DVH",
                table: "RolFamilias");

            migrationBuilder.DropIndex(
                name: "IX_Roles_Nombre",
                table: "Roles");

            migrationBuilder.DropIndex(
                name: "IX_Patentes_Nombre",
                table: "Patentes");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Patentes_DVH",
                table: "Patentes");

            migrationBuilder.DropIndex(
                name: "IX_Familias_Nombre",
                table: "Familias");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Familias_DVH",
                table: "Familias");

            migrationBuilder.DropCheckConstraint(
                name: "CK_FamiliaPatentes_DVH",
                table: "FamiliaPatentes");

            migrationBuilder.DropColumn(
                name: "DVH",
                table: "RolFamilias");

            migrationBuilder.DropColumn(
                name: "DVH",
                table: "Patentes");

            migrationBuilder.DropColumn(
                name: "DVH",
                table: "Familias");

            migrationBuilder.DropColumn(
                name: "DVH",
                table: "FamiliaPatentes");
        }
    }
}
