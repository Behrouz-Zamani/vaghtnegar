namespace VaghtNegar.Domain.Entities;

public sealed class MedicalVisitNote
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid PatientMedicalRecordId { get; private set; }
    public Guid PatientId { get; private set; }
    public Guid DoctorId { get; private set; }
    public Guid AppointmentId { get; private set; }
    public string? ChiefComplaint { get; private set; }
    public string? Symptoms { get; private set; }
    public string? Examination { get; private set; }
    public string? Diagnosis { get; private set; }
    public string? TreatmentPlan { get; private set; }
    public string? Prescription { get; private set; }
    public string? AdditionalNotes { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; } = DateTimeOffset.UtcNow;

    private MedicalVisitNote() { }

    public MedicalVisitNote(Guid recordId, Guid patientId, Guid doctorId, Guid appointmentId,
        string? chiefComplaint, string? symptoms, string? examination, string? diagnosis,
        string? treatmentPlan, string? prescription, string? additionalNotes)
    {
        if (recordId == Guid.Empty || patientId == Guid.Empty || doctorId == Guid.Empty || appointmentId == Guid.Empty)
            throw new ArgumentException("Medical record, patient, doctor and appointment are required.");

        PatientMedicalRecordId = recordId;
        PatientId = patientId;
        DoctorId = doctorId;
        AppointmentId = appointmentId;
        ChiefComplaint = Normalize(chiefComplaint, 2000, nameof(chiefComplaint));
        Symptoms = Normalize(symptoms, 4000, nameof(symptoms));
        Examination = Normalize(examination, 4000, nameof(examination));
        Diagnosis = Normalize(diagnosis, 3000, nameof(diagnosis));
        TreatmentPlan = Normalize(treatmentPlan, 4000, nameof(treatmentPlan));
        Prescription = Normalize(prescription, 4000, nameof(prescription));
        AdditionalNotes = Normalize(additionalNotes, 4000, nameof(additionalNotes));
    }

    private static string? Normalize(string? value, int maxLength, string parameterName)
    {
        if (value is null) return null;
        var normalized = value.Trim();
        if (normalized.Length > maxLength)
            throw new ArgumentException($"Value cannot exceed {maxLength} characters.", parameterName);
        return string.IsNullOrWhiteSpace(normalized) ? null : normalized;
    }
}