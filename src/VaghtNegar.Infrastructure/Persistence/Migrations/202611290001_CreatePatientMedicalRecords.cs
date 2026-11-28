using System;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using VaghtNegar.Infrastructure.Persistence;

#nullable disable

namespace VaghtNegar.Infrastructure.Persistence.Migrations;

[DbContext(typeof(VaghtNegarDbContext))]
[Migration("202611290001_CreatePatientMedicalRecords")]
public partial class CreatePatientMedicalRecords : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "PatientMedicalRecords",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                PatientId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                MedicalHistory = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true),
                Allergies = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                CurrentMedications = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                UpdatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PatientMedicalRecords", x => x.Id);
                table.ForeignKey("FK_PatientMedicalRecords_Patients_PatientId", x => x.PatientId,
                    "Patients", "Id", onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "MedicalVisitNotes",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                PatientMedicalRecordId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                PatientId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                DoctorId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                AppointmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ChiefComplaint = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                Symptoms = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true),
                Examination = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true),
                Diagnosis = table.Column<string>(type: "nvarchar(3000)", maxLength: 3000, nullable: true),
                TreatmentPlan = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true),
                Prescription = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true),
                AdditionalNotes = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true),
                CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MedicalVisitNotes", x => x.Id);
                table.ForeignKey("FK_MedicalVisitNotes_PatientMedicalRecords_PatientMedicalRecordId",
                    x => x.PatientMedicalRecordId, "PatientMedicalRecords", "Id", onDelete: ReferentialAction.Cascade);
                table.ForeignKey("FK_MedicalVisitNotes_Patients_PatientId", x => x.PatientId,
                    "Patients", "Id", onDelete: ReferentialAction.NoAction);
                table.ForeignKey("FK_MedicalVisitNotes_Doctors_DoctorId", x => x.DoctorId,
                    "Doctors", "Id", onDelete: ReferentialAction.NoAction);
                table.ForeignKey("FK_MedicalVisitNotes_Appointments_AppointmentId", x => x.AppointmentId,
                    "Appointments", "Id", onDelete: ReferentialAction.NoAction);
            });

        migrationBuilder.CreateIndex("IX_PatientMedicalRecords_PatientId", "PatientMedicalRecords", "PatientId", unique: true);
        migrationBuilder.CreateIndex("IX_MedicalVisitNotes_AppointmentId", "MedicalVisitNotes", "AppointmentId", unique: true);
        migrationBuilder.CreateIndex("IX_MedicalVisitNotes_PatientId_CreatedAtUtc", "MedicalVisitNotes", new[] { "PatientId", "CreatedAtUtc" });
        migrationBuilder.CreateIndex("IX_MedicalVisitNotes_DoctorId", "MedicalVisitNotes", "DoctorId");
        migrationBuilder.CreateIndex("IX_MedicalVisitNotes_PatientMedicalRecordId", "MedicalVisitNotes", "PatientMedicalRecordId");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "MedicalVisitNotes");
        migrationBuilder.DropTable(name: "PatientMedicalRecords");
    }
}
