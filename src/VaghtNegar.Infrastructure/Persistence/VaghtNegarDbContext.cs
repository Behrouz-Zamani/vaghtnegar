using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using VaghtNegar.Domain.Entities;
using VaghtNegar.Infrastructure.Persistence.Identity;

namespace VaghtNegar.Infrastructure.Persistence;

public sealed class VaghtNegarDbContext(DbContextOptions<VaghtNegarDbContext> options) : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>(options)
{
    public DbSet<Clinic> Clinics => Set<Clinic>();
    public DbSet<Doctor> Doctors => Set<Doctor>();
    public DbSet<Patient> Patients => Set<Patient>();
    public DbSet<Appointment> Appointments => Set<Appointment>();
    public DbSet<AppointmentBookingRequest> AppointmentBookingRequests => Set<AppointmentBookingRequest>();
    public DbSet<DoctorWorkingHour> DoctorWorkingHours => Set<DoctorWorkingHour>();
    public DbSet<PatientMedicalRecord> PatientMedicalRecords => Set<PatientMedicalRecord>();
    public DbSet<MedicalVisitNote> MedicalVisitNotes => Set<MedicalVisitNote>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<ApplicationUser>(entity =>
        {
            entity.Property(x => x.DisplayName).HasMaxLength(200).IsRequired();
            entity.Property(x => x.MobileNumber).HasMaxLength(20);
            entity.HasIndex(x => x.MobileNumber)
                .IsUnique()
                .HasFilter("[MobileNumber] IS NOT NULL");
        });


        modelBuilder.Entity<Clinic>(entity =>
        {
            entity.ToTable("Clinics");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Name).HasMaxLength(200).IsRequired();
            entity.Property(x => x.Slug).HasMaxLength(120).IsRequired();
            entity.HasIndex(x => x.Slug).IsUnique();
        });

        modelBuilder.Entity<Doctor>(entity =>
        {
            entity.ToTable("Doctors");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.FirstName).HasMaxLength(100).IsRequired();
            entity.Property(x => x.LastName).HasMaxLength(100).IsRequired();
            entity.Property(x => x.MedicalCode).HasMaxLength(50);
            entity.Property(x => x.VisitFeeToman).IsRequired();
            entity.Property(x => x.IdentityUserId).HasMaxLength(128);
            entity.HasIndex(x => x.IdentityUserId).IsUnique().HasFilter("[IdentityUserId] IS NOT NULL");
            entity.HasIndex(x => new { x.ClinicId, x.MedicalCode });
        });

        modelBuilder.Entity<Patient>(entity =>
        {
            entity.ToTable("Patients");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.FirstName).HasMaxLength(100).IsRequired();
            entity.Property(x => x.LastName).HasMaxLength(100).IsRequired();
            entity.Property(x => x.MobileNumber).HasMaxLength(20).IsRequired();
            entity.Property(x => x.IdentityUserId).HasMaxLength(128);
            entity.HasIndex(x => x.MobileNumber).IsUnique();
            entity.HasIndex(x => x.IdentityUserId)
                .IsUnique()
                .HasFilter("[IdentityUserId] IS NOT NULL");
        });

        modelBuilder.Entity<Appointment>(entity =>
        {
            entity.ToTable("Appointments");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Status).HasConversion<int>();
            entity.Property(x => x.PatientNote).HasMaxLength(1000);
            entity.HasIndex(x => new { x.DoctorId, x.StartsAtUtc });
            entity.HasIndex(x => new { x.ClinicId, x.StartsAtUtc });
        });

        modelBuilder.Entity<AppointmentBookingRequest>(entity =>
        {
            entity.ToTable("AppointmentBookingRequests");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.IdentityUserId).HasMaxLength(128);
            entity.Property(x => x.AccessTokenHash).HasMaxLength(128).IsRequired();
            entity.Property(x => x.Status).HasConversion<int>();
            entity.Property(x => x.PatientNote).HasMaxLength(1000);
            entity.Property(x => x.ReceiptContentType).HasMaxLength(100);
            entity.Property(x => x.ReceiptFileName).HasMaxLength(180);
            entity.Property(x => x.AdminNote).HasMaxLength(1000);
            entity.Property(x => x.ReviewedByIdentityUserId).HasMaxLength(128);
            entity.HasIndex(x => x.AccessTokenHash).IsUnique();
            entity.HasIndex(x => new { x.DoctorId, x.StartsAtUtc, x.Status });
            entity.HasIndex(x => new { x.PatientId, x.CreatedAtUtc });
        });


        modelBuilder.Entity<PatientMedicalRecord>(entity =>
        {
            entity.ToTable("PatientMedicalRecords");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.MedicalHistory).HasMaxLength(4000);
            entity.Property(x => x.Allergies).HasMaxLength(2000);
            entity.Property(x => x.CurrentMedications).HasMaxLength(2000);
            entity.HasIndex(x => x.PatientId).IsUnique();
            entity.HasOne<Patient>().WithMany().HasForeignKey(x => x.PatientId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<MedicalVisitNote>(entity =>
        {
            entity.ToTable("MedicalVisitNotes");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.ChiefComplaint).HasMaxLength(2000);
            entity.Property(x => x.Symptoms).HasMaxLength(4000);
            entity.Property(x => x.Examination).HasMaxLength(4000);
            entity.Property(x => x.Diagnosis).HasMaxLength(3000);
            entity.Property(x => x.TreatmentPlan).HasMaxLength(4000);
            entity.Property(x => x.Prescription).HasMaxLength(4000);
            entity.Property(x => x.AdditionalNotes).HasMaxLength(4000);
            entity.HasIndex(x => x.AppointmentId).IsUnique();
            entity.HasIndex(x => new { x.PatientId, x.CreatedAtUtc });
            entity.HasOne<PatientMedicalRecord>().WithMany().HasForeignKey(x => x.PatientMedicalRecordId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<Patient>().WithMany().HasForeignKey(x => x.PatientId).OnDelete(DeleteBehavior.NoAction);
            entity.HasOne<Doctor>().WithMany().HasForeignKey(x => x.DoctorId).OnDelete(DeleteBehavior.NoAction);
            entity.HasOne<Appointment>().WithMany().HasForeignKey(x => x.AppointmentId).OnDelete(DeleteBehavior.NoAction);
        });

        modelBuilder.Entity<DoctorWorkingHour>(entity =>
        {
            entity.ToTable("DoctorWorkingHours");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.DayOfWeek).HasConversion<int>();
            entity.Property(x => x.StartTime).HasColumnType("time");
            entity.Property(x => x.EndTime).HasColumnType("time");
            entity.HasIndex(x => new { x.DoctorId, x.DayOfWeek, x.StartTime });
            entity.HasOne<Doctor>().WithMany().HasForeignKey(x => x.DoctorId).OnDelete(DeleteBehavior.Cascade);
        });
    }
}