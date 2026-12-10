using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace MediVista.Core.Data.Migrations
{
    /// <inheritdoc />
    public partial class Emergency : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "EmergencyVisits",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CasualtyNo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    PatientId = table.Column<int>(type: "integer", nullable: false),
                    ArrivedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ArrivalMode = table.Column<int>(type: "integer", nullable: false),
                    Triage = table.Column<int>(type: "integer", nullable: false),
                    ChiefComplaint = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    Pulse = table.Column<int>(type: "integer", nullable: true),
                    BpSystolic = table.Column<int>(type: "integer", nullable: true),
                    BpDiastolic = table.Column<int>(type: "integer", nullable: true),
                    SpO2 = table.Column<int>(type: "integer", nullable: true),
                    RespiratoryRate = table.Column<int>(type: "integer", nullable: true),
                    Gcs = table.Column<int>(type: "integer", nullable: true),
                    BroughtBy = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    BroughtByPhone = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    IsMlc = table.Column<bool>(type: "boolean", nullable: false),
                    MlcNo = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    PoliceStation = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    InjuryDetails = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    PoliceInformedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DoctorId = table.Column<int>(type: "integer", nullable: true),
                    SeenAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Notes = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    Disposition = table.Column<int>(type: "integer", nullable: false),
                    ClosedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DispositionNote = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    AdmissionId = table.Column<int>(type: "integer", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    UpdatedBy = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EmergencyVisits", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EmergencyVisits_Admissions_AdmissionId",
                        column: x => x.AdmissionId,
                        principalTable: "Admissions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EmergencyVisits_Doctors_DoctorId",
                        column: x => x.DoctorId,
                        principalTable: "Doctors",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EmergencyVisits_Patients_PatientId",
                        column: x => x.PatientId,
                        principalTable: "Patients",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_EmergencyVisits_AdmissionId",
                table: "EmergencyVisits",
                column: "AdmissionId");

            migrationBuilder.CreateIndex(
                name: "IX_EmergencyVisits_CasualtyNo",
                table: "EmergencyVisits",
                column: "CasualtyNo",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EmergencyVisits_DoctorId",
                table: "EmergencyVisits",
                column: "DoctorId");

            migrationBuilder.CreateIndex(
                name: "IX_EmergencyVisits_MlcNo",
                table: "EmergencyVisits",
                column: "MlcNo",
                unique: true,
                filter: "\"MlcNo\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_EmergencyVisits_PatientId",
                table: "EmergencyVisits",
                column: "PatientId");

            migrationBuilder.CreateIndex(
                name: "IX_EmergencyVisits_Status_ArrivedAt",
                table: "EmergencyVisits",
                columns: new[] { "Status", "ArrivedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "EmergencyVisits");
        }
    }
}
