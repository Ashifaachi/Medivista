using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MediVista.Core.Data.Migrations
{
    /// <inheritdoc />
    public partial class DrugLicenseSetting : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "DrugLicenseNo",
                table: "HospitalSettings",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "DrugLicenseNo",
                table: "HospitalSettings");
        }
    }
}
