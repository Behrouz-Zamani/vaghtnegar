namespace VaghtNegar.Domain.Entities;

public sealed class PatientMedicalRecord
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid PatientId { get; private set; }
    public string? MedicalHistory { get; private set; }
    public string? Allergies { get; private set; }
    public string? CurrentMedications { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAtUtc { get; private set; } = DateTimeOffset.UtcNow;

    private PatientMedicalRecord() { }

    public PatientMedicalRecord(Guid patientId)
    {
        if (patientId == Guid.Empty) throw new ArgumentException("Patient is required.", nameof(patientId));
        PatientId = patientId;
    }

    public void UpdateClinicalBackground(string? medicalHistory, string? allergies, string? currentMedications)
    {
        MedicalHistory = Normalize(medicalHistory, 4000, nameof(medicalHistory));
        Allergies = Normalize(allergies, 2000, nameof(allergies));
        CurrentMedications = Normalize(currentMedications, 2000, nameof(currentMedications));
        UpdatedAtUtc = DateTimeOffset.UtcNow;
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