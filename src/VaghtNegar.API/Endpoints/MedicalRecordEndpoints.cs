using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using VaghtNegar.Domain.Entities;
using VaghtNegar.Domain.Enums;
using VaghtNegar.Infrastructure.Persistence;

namespace VaghtNegar.API.Endpoints;

public static class MedicalRecordEndpoints
{
    public static IEndpointRouteBuilder MapMedicalRecordEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/me/medical-records")
            .WithTags("Medical records")
            .RequireAuthorization(policy => policy.RequireRole("Doctor"));

        group.MapGet("/patients", async (
            ClaimsPrincipal user, VaghtNegarDbContext db, CancellationToken ct) =>
        {
            var subject = user.FindFirstValue("sub");
            if (string.IsNullOrWhiteSpace(subject)) return Results.Forbid();
            var doctor = await db.Doctors.AsNoTracking()
                .SingleOrDefaultAsync(x => x.IdentityUserId == subject && x.IsActive, ct);
            if (doctor is null) return Results.Forbid();

            var patients = await db.Appointments.AsNoTracking()
                .Where(x => x.DoctorId == doctor.Id &&
                    (x.Status == AppointmentStatus.Confirmed || x.Status == AppointmentStatus.Completed))
                .Join(db.Patients.AsNoTracking().Where(x => x.IsActive),
                    appointment => appointment.PatientId, patient => patient.Id,
                    (appointment, patient) => new
                    {
                        PatientId = patient.Id,
                        PatientName = patient.FirstName + " " + patient.LastName,
                        patient.MobileNumber,
                        appointment.StartsAtUtc
                    })
                .OrderByDescending(x => x.StartsAtUtc)
                .ToListAsync(ct);

            return Results.Ok(patients.GroupBy(x => x.PatientId)
                .Select(g => new MedicalRecordPatientItemDto(g.Key, g.First().PatientName, g.First().MobileNumber))
                .ToList());
        }).WithName("GetMyMedicalRecordPatients");

        group.MapGet("/{patientId:guid}", async (
            Guid patientId, ClaimsPrincipal user, VaghtNegarDbContext db, CancellationToken ct) =>
        {
            var subject = user.FindFirstValue("sub");
            if (string.IsNullOrWhiteSpace(subject)) return Results.Forbid();

            var doctor = await db.Doctors.AsNoTracking()
                .SingleOrDefaultAsync(x => x.IdentityUserId == subject && x.IsActive, ct);
            if (doctor is null) return Results.Forbid();

            var hasRelationship = await db.Appointments.AsNoTracking().AnyAsync(x =>
                x.DoctorId == doctor.Id && x.PatientId == patientId &&
                (x.Status == AppointmentStatus.Confirmed || x.Status == AppointmentStatus.Completed), ct);
            if (!hasRelationship) return Results.NotFound();

            var patient = await db.Patients.AsNoTracking()
                .Where(x => x.Id == patientId && x.IsActive)
                .Select(x => new { x.Id, x.FirstName, x.LastName, x.MobileNumber, x.BirthDate })
                .SingleOrDefaultAsync(ct);
            if (patient is null) return Results.NotFound();

            var record = await db.PatientMedicalRecords.AsNoTracking()
                .SingleOrDefaultAsync(x => x.PatientId == patientId, ct);
            var relatedAppointments = await db.Appointments.AsNoTracking()
                .Where(x => x.DoctorId == doctor.Id && x.PatientId == patientId &&
                    (x.Status == AppointmentStatus.Confirmed || x.Status == AppointmentStatus.Completed))
                .OrderByDescending(x => x.StartsAtUtc)
                .Select(x => new { x.Id, x.StartsAtUtc, x.Status })
                .ToListAsync(ct);
            var appointmentDtos = relatedAppointments
                .Select(x => new MedicalRecordAppointmentDto(x.Id, x.StartsAtUtc, x.Status.ToString()))
                .ToList();

            var visits = await db.MedicalVisitNotes.AsNoTracking()
                .Where(x => x.PatientId == patientId && x.DoctorId == doctor.Id)
                .OrderByDescending(x => x.CreatedAtUtc)
                .Select(x => new MedicalVisitNoteDto(
                    x.Id, x.AppointmentId, x.ChiefComplaint, x.Symptoms, x.Examination,
                    x.Diagnosis, x.TreatmentPlan, x.Prescription, x.AdditionalNotes, x.CreatedAtUtc))
                .ToListAsync(ct);

            return Results.Ok(new MedicalRecordDto(
                patient.Id, patient.FirstName, patient.LastName, patient.MobileNumber, patient.BirthDate,
                record?.MedicalHistory, record?.Allergies, record?.CurrentMedications,
                record?.UpdatedAtUtc, visits, appointmentDtos));
        }).WithName("GetMyPatientMedicalRecord");

        group.MapPost("/{patientId:guid}/visits", async (
            Guid patientId, CreateMedicalVisitNoteRequest request, ClaimsPrincipal user,
            VaghtNegarDbContext db, CancellationToken ct) =>
        {
            var subject = user.FindFirstValue("sub");
            if (string.IsNullOrWhiteSpace(subject)) return Results.Forbid();

            var doctor = await db.Doctors.SingleOrDefaultAsync(
                x => x.IdentityUserId == subject && x.IsActive, ct);
            if (doctor is null) return Results.Forbid();

            var appointment = await db.Appointments.SingleOrDefaultAsync(
                x => x.Id == request.AppointmentId && x.PatientId == patientId &&
                     x.DoctorId == doctor.Id &&
                     (x.Status == AppointmentStatus.Confirmed || x.Status == AppointmentStatus.Completed), ct);
            if (appointment is null)
                return Results.NotFound(new { message = "نوبت معتبر و مرتبط با این پزشک و بیمار پیدا نشد." });

            if (await db.MedicalVisitNotes.AnyAsync(x => x.AppointmentId == appointment.Id, ct))
                return Results.Conflict(new { message = "برای این نوبت قبلاً گزارش پزشکی ثبت شده است." });

            var patientExists = await db.Patients.AnyAsync(x => x.Id == patientId && x.IsActive, ct);
            if (!patientExists) return Results.NotFound();

            var record = await db.PatientMedicalRecords.SingleOrDefaultAsync(x => x.PatientId == patientId, ct);
            if (record is null)
            {
                record = new PatientMedicalRecord(patientId);
                db.PatientMedicalRecords.Add(record);
            }

            record.UpdateClinicalBackground(request.MedicalHistory, request.Allergies, request.CurrentMedications);
            var note = new MedicalVisitNote(
                record.Id, patientId, doctor.Id, appointment.Id,
                request.ChiefComplaint, request.Symptoms, request.Examination,
                request.Diagnosis, request.TreatmentPlan, request.Prescription, request.AdditionalNotes);

            db.MedicalVisitNotes.Add(note);
            await db.SaveChangesAsync(ct);

            return Results.Created($"/api/v1/me/medical-records/{patientId}",
                new MedicalVisitNoteDto(note.Id, note.AppointmentId, note.ChiefComplaint, note.Symptoms,
                    note.Examination, note.Diagnosis, note.TreatmentPlan, note.Prescription,
                    note.AdditionalNotes, note.CreatedAtUtc));
        }).WithName("CreateMedicalVisitNote");

        return endpoints;
    }
}

public sealed record CreateMedicalVisitNoteRequest(
    Guid AppointmentId,
    string? MedicalHistory,
    string? Allergies,
    string? CurrentMedications,
    string? ChiefComplaint,
    string? Symptoms,
    string? Examination,
    string? Diagnosis,
    string? TreatmentPlan,
    string? Prescription,
    string? AdditionalNotes);

public sealed record MedicalRecordDto(
    Guid PatientId, string FirstName, string LastName, string MobileNumber, DateOnly? BirthDate,
    string? MedicalHistory, string? Allergies, string? CurrentMedications,
    DateTimeOffset? UpdatedAtUtc, IReadOnlyList<MedicalVisitNoteDto> Visits, IReadOnlyList<MedicalRecordAppointmentDto> Appointments);

public sealed record MedicalRecordPatientItemDto(Guid PatientId, string PatientName, string MobileNumber);
public sealed record MedicalRecordAppointmentDto(Guid Id, DateTimeOffset StartsAtUtc, string Status);

public sealed record MedicalVisitNoteDto(
    Guid Id, Guid AppointmentId, string? ChiefComplaint, string? Symptoms, string? Examination,
    string? Diagnosis, string? TreatmentPlan, string? Prescription, string? AdditionalNotes,
    DateTimeOffset CreatedAtUtc);
