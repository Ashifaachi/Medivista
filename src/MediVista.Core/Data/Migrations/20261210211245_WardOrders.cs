using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MediVista.Core.Data.Migrations
{
    /// <inheritdoc />
    public partial class WardOrders : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "OrderItemId",
                table: "IpCharges",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "AdmissionId",
                table: "InvestigationOrders",
                type: "integer",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "OrderItemId",
                table: "IpCharges");

            migrationBuilder.DropColumn(
                name: "AdmissionId",
                table: "InvestigationOrders");
        }
    }
}
