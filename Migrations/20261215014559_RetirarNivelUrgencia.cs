using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MecaniCar360.Migrations
{
    /// <inheritdoc />
    public partial class RetirarNivelUrgencia : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Urgencia",
                table: "OrdenesTrabajo");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "Urgencia",
                table: "OrdenesTrabajo",
                type: "int",
                nullable: false,
                defaultValue: 1); // 1 = Media, el valor que usaban todas las órdenes
        }
    }
}
