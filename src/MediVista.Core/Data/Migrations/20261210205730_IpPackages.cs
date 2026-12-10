using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace MediVista.Core.Data.Migrations
{
    /// <inheritdoc />
    public partial class IpPackages : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "PackageAmount",
                table: "Admissions",
                type: "numeric(14,2)",
                precision: 14,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PackageBy",
                table: "Admissions",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PackageId",
                table: "Admissions",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PackageNote",
                table: "Admissions",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "IpPackages",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    StayDays = table.Column<int>(type: "integer", nullable: false),
                    IncludesConsultation = table.Column<bool>(type: "boolean", nullable: false),
                    IncludesProcedures = table.Column<bool>(type: "boolean", nullable: false),
                    IncludesLab = table.Column<bool>(type: "boolean", nullable: false),
                    IncludesRadiology = table.Column<bool>(type: "boolean", nullable: false),
                    Notes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    UpdatedBy = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IpPackages", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Admissions_PackageId",
                table: "Admissions",
                column: "PackageId");

            migrationBuilder.CreateIndex(
                name: "IX_IpPackages_Code",
                table: "IpPackages",
                column: "Code",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_Admissions_IpPackages_PackageId",
                table: "Admissions",
                column: "PackageId",
                principalTable: "IpPackages",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Admissions_IpPackages_PackageId",
                table: "Admissions");

            migrationBuilder.DropTable(
                name: "IpPackages");

            migrationBuilder.DropIndex(
                name: "IX_Admissions_PackageId",
                table: "Admissions");

            migrationBuilder.DropColumn(
                name: "PackageAmount",
                table: "Admissions");

            migrationBuilder.DropColumn(
                name: "PackageBy",
                table: "Admissions");

            migrationBuilder.DropColumn(
                name: "PackageId",
                table: "Admissions");

            migrationBuilder.DropColumn(
                name: "PackageNote",
                table: "Admissions");
        }
    }
}
