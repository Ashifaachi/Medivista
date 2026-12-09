using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace MediVista.Core.Data.Migrations
{
    /// <inheritdoc />
    public partial class Phase2Investigations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "SampleType",
                table: "ServiceItems",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "TurnaroundHours",
                table: "ServiceItems",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "OrderItemId",
                table: "BillItems",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "InvestigationOrders",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    OrderNo = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Type = table.Column<int>(type: "integer", nullable: false),
                    PatientId = table.Column<int>(type: "integer", nullable: false),
                    OpVisitId = table.Column<int>(type: "integer", nullable: true),
                    DoctorId = table.Column<int>(type: "integer", nullable: true),
                    Priority = table.Column<int>(type: "integer", nullable: false),
                    ClinicalNotes = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    OrderedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    SampleNo = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    UpdatedBy = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InvestigationOrders", x => x.Id);
                    table.ForeignKey(
                        name: "FK_InvestigationOrders_Doctors_DoctorId",
                        column: x => x.DoctorId,
                        principalTable: "Doctors",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_InvestigationOrders_OpVisits_OpVisitId",
                        column: x => x.OpVisitId,
                        principalTable: "OpVisits",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_InvestigationOrders_Patients_PatientId",
                        column: x => x.PatientId,
                        principalTable: "Patients",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "LabParameters",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ServiceItemId = table.Column<int>(type: "integer", nullable: false),
                    Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Unit = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    SortOrder = table.Column<int>(type: "integer", nullable: false),
                    ResultType = table.Column<int>(type: "integer", nullable: false),
                    Options = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    NormalValues = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    DecimalPlaces = table.Column<int>(type: "integer", nullable: false),
                    Section = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    UpdatedBy = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LabParameters", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LabParameters_ServiceItems_ServiceItemId",
                        column: x => x.ServiceItemId,
                        principalTable: "ServiceItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "RadiologyTemplates",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ServiceItemId = table.Column<int>(type: "integer", nullable: true),
                    Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Technique = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    Findings = table.Column<string>(type: "text", nullable: true),
                    Impression = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    UpdatedBy = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RadiologyTemplates", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "InvestigationOrderItems",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    OrderId = table.Column<int>(type: "integer", nullable: false),
                    ServiceItemId = table.Column<int>(type: "integer", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    BillId = table.Column<int>(type: "integer", nullable: true),
                    BillItemId = table.Column<int>(type: "integer", nullable: true),
                    CreatedFromBill = table.Column<bool>(type: "boolean", nullable: false),
                    CollectedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CollectedBy = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    PerformedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    PerformedBy = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    ResultEnteredAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ResultEnteredBy = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    ValidatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ValidatedBy = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    RejectionReason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    Remarks = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    Technique = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    Findings = table.Column<string>(type: "text", nullable: true),
                    Impression = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    UpdatedBy = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InvestigationOrderItems", x => x.Id);
                    table.ForeignKey(
                        name: "FK_InvestigationOrderItems_BillItems_BillItemId",
                        column: x => x.BillItemId,
                        principalTable: "BillItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_InvestigationOrderItems_Bills_BillId",
                        column: x => x.BillId,
                        principalTable: "Bills",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_InvestigationOrderItems_InvestigationOrders_OrderId",
                        column: x => x.OrderId,
                        principalTable: "InvestigationOrders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_InvestigationOrderItems_ServiceItems_ServiceItemId",
                        column: x => x.ServiceItemId,
                        principalTable: "ServiceItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "LabReferenceRanges",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    LabParameterId = table.Column<int>(type: "integer", nullable: false),
                    Gender = table.Column<int>(type: "integer", nullable: true),
                    AgeFromYears = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    AgeToYears = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    Low = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: true),
                    High = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: true),
                    CriticalLow = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: true),
                    CriticalHigh = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: true),
                    NormalText = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LabReferenceRanges", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LabReferenceRanges_LabParameters_LabParameterId",
                        column: x => x.LabParameterId,
                        principalTable: "LabParameters",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "LabResults",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    OrderItemId = table.Column<int>(type: "integer", nullable: false),
                    LabParameterId = table.Column<int>(type: "integer", nullable: false),
                    Value = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    NumericValue = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: true),
                    Flag = table.Column<int>(type: "integer", nullable: false),
                    ReferenceText = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LabResults", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LabResults_InvestigationOrderItems_OrderItemId",
                        column: x => x.OrderItemId,
                        principalTable: "InvestigationOrderItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_LabResults_LabParameters_LabParameterId",
                        column: x => x.LabParameterId,
                        principalTable: "LabParameters",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_InvestigationOrderItems_BillId",
                table: "InvestigationOrderItems",
                column: "BillId");

            migrationBuilder.CreateIndex(
                name: "IX_InvestigationOrderItems_BillItemId",
                table: "InvestigationOrderItems",
                column: "BillItemId");

            migrationBuilder.CreateIndex(
                name: "IX_InvestigationOrderItems_OrderId",
                table: "InvestigationOrderItems",
                column: "OrderId");

            migrationBuilder.CreateIndex(
                name: "IX_InvestigationOrderItems_ServiceItemId",
                table: "InvestigationOrderItems",
                column: "ServiceItemId");

            migrationBuilder.CreateIndex(
                name: "IX_InvestigationOrderItems_Status",
                table: "InvestigationOrderItems",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_InvestigationOrders_DoctorId",
                table: "InvestigationOrders",
                column: "DoctorId");

            migrationBuilder.CreateIndex(
                name: "IX_InvestigationOrders_OpVisitId",
                table: "InvestigationOrders",
                column: "OpVisitId");

            migrationBuilder.CreateIndex(
                name: "IX_InvestigationOrders_OrderNo",
                table: "InvestigationOrders",
                column: "OrderNo",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_InvestigationOrders_PatientId_OrderedAt",
                table: "InvestigationOrders",
                columns: new[] { "PatientId", "OrderedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_InvestigationOrders_SampleNo",
                table: "InvestigationOrders",
                column: "SampleNo",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_LabParameters_ServiceItemId_SortOrder",
                table: "LabParameters",
                columns: new[] { "ServiceItemId", "SortOrder" });

            migrationBuilder.CreateIndex(
                name: "IX_LabReferenceRanges_LabParameterId",
                table: "LabReferenceRanges",
                column: "LabParameterId");

            migrationBuilder.CreateIndex(
                name: "IX_LabResults_LabParameterId",
                table: "LabResults",
                column: "LabParameterId");

            migrationBuilder.CreateIndex(
                name: "IX_LabResults_OrderItemId_LabParameterId",
                table: "LabResults",
                columns: new[] { "OrderItemId", "LabParameterId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "LabReferenceRanges");

            migrationBuilder.DropTable(
                name: "LabResults");

            migrationBuilder.DropTable(
                name: "RadiologyTemplates");

            migrationBuilder.DropTable(
                name: "InvestigationOrderItems");

            migrationBuilder.DropTable(
                name: "LabParameters");

            migrationBuilder.DropTable(
                name: "InvestigationOrders");

            migrationBuilder.DropColumn(
                name: "SampleType",
                table: "ServiceItems");

            migrationBuilder.DropColumn(
                name: "TurnaroundHours",
                table: "ServiceItems");

            migrationBuilder.DropColumn(
                name: "OrderItemId",
                table: "BillItems");
        }
    }
}
