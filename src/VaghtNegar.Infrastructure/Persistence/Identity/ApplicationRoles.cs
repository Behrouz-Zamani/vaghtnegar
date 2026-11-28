namespace VaghtNegar.Infrastructure.Persistence.Identity;

public static class ApplicationRoles
{
    public const string Patient = "Patient";
    public const string Doctor = "Doctor";
    public const string Receptionist = "Receptionist";
    public const string ClinicAdmin = "ClinicAdmin";
    public const string SuperAdmin = "SuperAdmin";

    public static readonly string[] All =
    [
        Patient,
        Doctor,
        Receptionist,
        ClinicAdmin,
        SuperAdmin
    ];
}
