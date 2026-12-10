using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace MediVista.Core.Data.Migrations
{
    /// <inheritdoc />
    public partial class OperationTheatre : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "OperationTheatres",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    HourlyRate = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    UpdatedBy = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OperationTheatres", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Surgeries",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    SurgeryNo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    AdmissionId = table.Column<int>(type: "integer", nullable: false),
                    TheatreId = table.Column<int>(type: "integer", nullable: false),
                    ProcedureServiceId = table.Column<int>(type: "integer", nullable: true),
                    ProcedureName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    SurgeonId = table.Column<int>(type: "integer", nullable: false),
                    AnaesthetistId = table.Column<int>(type: "integer", nullable: true),
                    AssistantName = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    AnaesthesiaType = table.Column<int>(type: "integer", nullable: false),
                    ScheduledAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ExpectedMinutes = table.Column<int>(type: "integer", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    PreOpDiagnosis = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    ConsentTaken = table.Column<bool>(type: "boolean", nullable: false),
                    ChecklistDone = table.Column<bool>(type: "boolean", nullable: false),
                    StartedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    EndedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    OperativeNotes = table.Column<string>(type: "character varying(8000)", maxLength: 8000, nullable: true),
                    AnaesthesiaNotes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    Complications = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    CancelReason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    UpdatedBy = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Surgeries", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Surgeries_Admissions_AdmissionId",
                        column: x => x.AdmissionId,
                        principalTable: "Admissions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Surgeries_Doctors_AnaesthetistId",
                        column: x => x.AnaesthetistId,
                        principalTable: "Doctors",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Surgeries_Doctors_SurgeonId",
                        column: x => x.SurgeonId,
                        principalTable: "Doctors",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Surgeries_OperationTheatres_TheatreId",
                        column: x => x.TheatreId,
                        principalTable: "OperationTheatres",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Surgeries_ServiceItems_ProcedureServiceId",
                        column: x => x.ProcedureServiceId,
                        principalTable: "ServiceItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SurgeryImplant",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    SurgeryId = table.Column<int>(type: "integer", nullable: false),
                    Name = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    Manufacturer = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    SerialNo = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    Quantity = table.Column<decimal>(type: "numeric(14,3)", precision: 14, scale: 3, nullable: false),
                    Rate = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    UpdatedBy = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SurgeryImplant", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SurgeryImplant_Surgeries_SurgeryId",
                        column: x => x.SurgeryId,
                        principalTable: "Surgeries",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_OperationTheatres_Code",
                table: "OperationTheatres",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Surgeries_AdmissionId",
                table: "Surgeries",
                column: "AdmissionId");

            migrationBuilder.CreateIndex(
                name: "IX_Surgeries_AnaesthetistId",
                table: "Surgeries",
                column: "AnaesthetistId");

            migrationBuilder.CreateIndex(
                name: "IX_Surgeries_ProcedureServiceId",
                table: "Surgeries",
                column: "ProcedureServiceId");

            migrationBuilder.CreateIndex(
                name: "IX_Surgeries_SurgeonId",
                table: "Surgeries",
                column: "SurgeonId");

            migrationBuilder.CreateIndex(
                name: "IX_Surgeries_SurgeryNo",
                table: "Surgeries",
                column: "SurgeryNo",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Surgeries_TheatreId_ScheduledAt",
                table: "Surgeries",
                columns: new[] { "TheatreId", "ScheduledAt" });

            migrationBuilder.CreateIndex(
                name: "IX_SurgeryImplant_SurgeryId",
                table: "SurgeryImplant",
                column: "SurgeryId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SurgeryImplant");

            migrationBuilder.DropTable(
                name: "Surgeries");

            migrationBuilder.DropTable(
                name: "OperationTheatres");
        }
    }
}
