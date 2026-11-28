using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using VaghtNegar.Domain.Enums;
using VaghtNegar.Infrastructure.Persistence;

#nullable disable

namespace VaghtNegar.Infrastructure.Persistence.Migrations;

[DbContext(typeof(VaghtNegarDbContext))]
partial class VaghtNegarDbContextModelSnapshot : ModelSnapshot
{
    protected override void BuildModel(ModelBuilder modelBuilder)
    {
        modelBuilder
            .HasAnnotation("ProductVersion", "10.0.0")
            .HasAnnotation("Relational:MaxIdentifierLength", 128);

        modelBuilder.Entity<VaghtNegar.Domain.Entities.AppointmentBookingRequest>(entity =>
        {
            entity.Property<Guid>("Id").ValueGeneratedOnAdd().HasColumnType("uniqueidentifier");
            entity.Property<Guid>("ClinicId").HasColumnType("uniqueidentifier");
            entity.Property<Guid>("DoctorId").HasColumnType("uniqueidentifier");
            entity.Property<Guid?>("PatientId").HasColumnType("uniqueidentifier");
            entity.Property<string>("IdentityUserId").HasMaxLength(128).HasColumnType("nvarchar(128)");
            entity.Property<DateTimeOffset>("StartsAtUtc").HasColumnType("datetimeoffset");
            entity.Property<DateTimeOffset>("EndsAtUtc").HasColumnType("datetimeoffset");
            entity.Property<long>("VisitFeeToman").HasColumnType("bigint");
            entity.Property<string>("PatientNote").HasMaxLength(1000).HasColumnType("nvarchar(1000)");
            entity.Property<string>("AccessTokenHash").IsRequired().HasMaxLength(128).HasColumnType("nvarchar(128)");
            entity.Property<AppointmentBookingRequestStatus>("Status").HasColumnType("int");
            entity.Property<DateTimeOffset>("CreatedAtUtc").HasColumnType("datetimeoffset");
            entity.Property<DateTimeOffset>("HoldExpiresAtUtc").HasColumnType("datetimeoffset");
            entity.Property<byte[]>("ReceiptContent").HasColumnType("varbinary(max)");
            entity.Property<string>("ReceiptContentType").HasMaxLength(100).HasColumnType("nvarchar(100)");
            entity.Property<string>("ReceiptFileName").HasMaxLength(180).HasColumnType("nvarchar(180)");
            entity.Property<DateTimeOffset?>("ReceiptSubmittedAtUtc").HasColumnType("datetimeoffset");
            entity.Property<string>("AdminNote").HasMaxLength(1000).HasColumnType("nvarchar(1000)");
            entity.Property<DateTimeOffset?>("ReviewedAtUtc").HasColumnType("datetimeoffset");
            entity.Property<string>("ReviewedByIdentityUserId").HasMaxLength(128).HasColumnType("nvarchar(128)");
            entity.HasKey("Id");
            entity.HasIndex("AccessTokenHash").IsUnique();
            entity.HasIndex("DoctorId", "StartsAtUtc", "Status");
            entity.HasIndex("PatientId", "CreatedAtUtc");
            entity.ToTable("AppointmentBookingRequests");
        });

        modelBuilder.Entity<VaghtNegar.Domain.Entities.Appointment>(entity =>
        {
            entity.Property<Guid>("Id").ValueGeneratedOnAdd().HasColumnType("uniqueidentifier");
            entity.Property<Guid>("ClinicId").HasColumnType("uniqueidentifier");
            entity.Property<Guid>("DoctorId").HasColumnType("uniqueidentifier");
            entity.Property<Guid>("PatientId").HasColumnType("uniqueidentifier");
            entity.Property<DateTimeOffset>("StartsAtUtc").HasColumnType("datetimeoffset");
            entity.Property<DateTimeOffset>("EndsAtUtc").HasColumnType("datetimeoffset");
            entity.Property<AppointmentStatus>("Status").HasColumnType("int");
            entity.Property<string>("PatientNote").HasMaxLength(1000).HasColumnType("nvarchar(1000)");
            entity.Property<DateTimeOffset>("CreatedAtUtc").HasColumnType("datetimeoffset");
            entity.HasKey("Id");
            entity.HasIndex("ClinicId", "StartsAtUtc");
            entity.HasIndex("DoctorId", "StartsAtUtc");
            entity.ToTable("Appointments");
        });

        modelBuilder.Entity<VaghtNegar.Domain.Entities.Clinic>(entity =>
        {
            entity.Property<Guid>("Id").ValueGeneratedOnAdd().HasColumnType("uniqueidentifier");
            entity.Property<string>("Name").IsRequired().HasMaxLength(200).HasColumnType("nvarchar(200)");
            entity.Property<string>("Slug").IsRequired().HasMaxLength(120).HasColumnType("nvarchar(120)");
            entity.Property<bool>("IsActive").HasColumnType("bit");
            entity.Property<DateTimeOffset>("CreatedAtUtc").HasColumnType("datetimeoffset");
            entity.Property<DateTimeOffset?>("UpdatedAtUtc").HasColumnType("datetimeoffset");
            entity.HasKey("Id");
            entity.HasIndex("Slug").IsUnique();
            entity.ToTable("Clinics");
        });

        modelBuilder.Entity<VaghtNegar.Domain.Entities.Doctor>(entity =>
        {
            entity.Property<Guid>("Id").ValueGeneratedOnAdd().HasColumnType("uniqueidentifier");
            entity.Property<Guid>("ClinicId").HasColumnType("uniqueidentifier");
            entity.Property<string>("FirstName").IsRequired().HasMaxLength(100).HasColumnType("nvarchar(100)");
            entity.Property<string>("LastName").IsRequired().HasMaxLength(100).HasColumnType("nvarchar(100)");
            entity.Property<string>("MedicalCode").HasMaxLength(50).HasColumnType("nvarchar(50)");
            entity.Property<long>("VisitFeeToman").HasColumnType("bigint");
            entity.Property<string>("IdentityUserId").HasMaxLength(128).HasColumnType("nvarchar(128)");
            entity.Property<bool>("IsActive").HasColumnType("bit");
            entity.Property<DateTimeOffset>("CreatedAtUtc").HasColumnType("datetimeoffset");
            entity.Property<DateTimeOffset?>("UpdatedAtUtc").HasColumnType("datetimeoffset");
            entity.HasKey("Id");
            entity.HasIndex("ClinicId", "MedicalCode");
            entity.HasIndex("IdentityUserId").IsUnique().HasFilter("[IdentityUserId] IS NOT NULL");
            entity.ToTable("Doctors");
        });

        modelBuilder.Entity<VaghtNegar.Domain.Entities.DoctorWorkingHour>(entity =>
        {
            entity.Property<Guid>("Id").ValueGeneratedOnAdd().HasColumnType("uniqueidentifier");
            entity.Property<Guid>("DoctorId").HasColumnType("uniqueidentifier");
            entity.Property<DayOfWeek>("DayOfWeek").HasConversion<int>().HasColumnType("int");
            entity.Property<TimeOnly>("StartTime").HasColumnType("time");
            entity.Property<TimeOnly>("EndTime").HasColumnType("time");
            entity.Property<int>("SlotDurationMinutes").HasColumnType("int");
            entity.Property<bool>("IsActive").HasColumnType("bit");
            entity.HasKey("Id");
            entity.HasIndex("DoctorId", "DayOfWeek", "StartTime");
            entity.ToTable("DoctorWorkingHours");
        });

        modelBuilder.Entity<VaghtNegar.Domain.Entities.DoctorWorkingHour>()
            .HasOne<VaghtNegar.Domain.Entities.Doctor>()
            .WithMany()
            .HasForeignKey("DoctorId")
            .OnDelete(DeleteBehavior.Cascade)
            .IsRequired();

        modelBuilder.Entity<VaghtNegar.Domain.Entities.Patient>(entity =>
        {
            entity.Property<Guid>("Id").ValueGeneratedOnAdd().HasColumnType("uniqueidentifier");
            entity.Property<string>("FirstName").IsRequired().HasMaxLength(100).HasColumnType("nvarchar(100)");
            entity.Property<string>("LastName").IsRequired().HasMaxLength(100).HasColumnType("nvarchar(100)");
            entity.Property<string>("MobileNumber").IsRequired().HasMaxLength(20).HasColumnType("nvarchar(20)");
            entity.Property<DateOnly?>("BirthDate").HasColumnType("date");
            entity.Property<DateTimeOffset>("CreatedAtUtc").HasColumnType("datetimeoffset");
            entity.Property<string>("IdentityUserId").HasMaxLength(128).HasColumnType("nvarchar(128)");
            entity.Property<bool>("IsActive").HasColumnType("bit");
            entity.Property<DateTimeOffset?>("UpdatedAtUtc").HasColumnType("datetimeoffset");
            entity.HasKey("Id");
            entity.HasIndex("IdentityUserId").IsUnique().HasFilter("[IdentityUserId] IS NOT NULL");
            entity.HasIndex("MobileNumber").IsUnique();
            entity.ToTable("Patients");
        });

        modelBuilder.Entity<VaghtNegar.Domain.Entities.PatientMedicalRecord>(entity =>
        {
            entity.Property<Guid>("Id").ValueGeneratedOnAdd().HasColumnType("uniqueidentifier");
            entity.Property<Guid>("PatientId").HasColumnType("uniqueidentifier");
            entity.Property<string>("MedicalHistory").HasMaxLength(4000).HasColumnType("nvarchar(4000)");
            entity.Property<string>("Allergies").HasMaxLength(2000).HasColumnType("nvarchar(2000)");
            entity.Property<string>("CurrentMedications").HasMaxLength(2000).HasColumnType("nvarchar(2000)");
            entity.Property<DateTimeOffset>("CreatedAtUtc").HasColumnType("datetimeoffset");
            entity.Property<DateTimeOffset>("UpdatedAtUtc").HasColumnType("datetimeoffset");
            entity.HasKey("Id");
            entity.HasIndex("PatientId").IsUnique();
            entity.ToTable("PatientMedicalRecords");
        });

        modelBuilder.Entity<VaghtNegar.Domain.Entities.PatientMedicalRecord>()
            .HasOne<VaghtNegar.Domain.Entities.Patient>()
            .WithMany()
            .HasForeignKey("PatientId")
            .OnDelete(DeleteBehavior.Cascade)
            .IsRequired();

        modelBuilder.Entity<VaghtNegar.Domain.Entities.MedicalVisitNote>(entity =>
        {
            entity.Property<Guid>("Id").ValueGeneratedOnAdd().HasColumnType("uniqueidentifier");
            entity.Property<Guid>("PatientMedicalRecordId").HasColumnType("uniqueidentifier");
            entity.Property<Guid>("PatientId").HasColumnType("uniqueidentifier");
            entity.Property<Guid>("DoctorId").HasColumnType("uniqueidentifier");
            entity.Property<Guid>("AppointmentId").HasColumnType("uniqueidentifier");
            entity.Property<string>("ChiefComplaint").HasMaxLength(2000).HasColumnType("nvarchar(2000)");
            entity.Property<string>("Symptoms").HasMaxLength(4000).HasColumnType("nvarchar(4000)");
            entity.Property<string>("Examination").HasMaxLength(4000).HasColumnType("nvarchar(4000)");
            entity.Property<string>("Diagnosis").HasMaxLength(3000).HasColumnType("nvarchar(3000)");
            entity.Property<string>("TreatmentPlan").HasMaxLength(4000).HasColumnType("nvarchar(4000)");
            entity.Property<string>("Prescription").HasMaxLength(4000).HasColumnType("nvarchar(4000)");
            entity.Property<string>("AdditionalNotes").HasMaxLength(4000).HasColumnType("nvarchar(4000)");
            entity.Property<DateTimeOffset>("CreatedAtUtc").HasColumnType("datetimeoffset");
            entity.HasKey("Id");
            entity.HasIndex("AppointmentId").IsUnique();
            entity.HasIndex("DoctorId");
            entity.HasIndex("PatientId", "CreatedAtUtc");
            entity.HasIndex("PatientMedicalRecordId");
            entity.ToTable("MedicalVisitNotes");
        });

        modelBuilder.Entity<VaghtNegar.Domain.Entities.MedicalVisitNote>()
            .HasOne<VaghtNegar.Domain.Entities.PatientMedicalRecord>()
            .WithMany()
            .HasForeignKey("PatientMedicalRecordId")
            .OnDelete(DeleteBehavior.Cascade)
            .IsRequired();

        modelBuilder.Entity<VaghtNegar.Domain.Entities.MedicalVisitNote>()
            .HasOne<VaghtNegar.Domain.Entities.Patient>()
            .WithMany()
            .HasForeignKey("PatientId")
            .OnDelete(DeleteBehavior.NoAction)
            .IsRequired();

        modelBuilder.Entity<VaghtNegar.Domain.Entities.MedicalVisitNote>()
            .HasOne<VaghtNegar.Domain.Entities.Doctor>()
            .WithMany()
            .HasForeignKey("DoctorId")
            .OnDelete(DeleteBehavior.NoAction)
            .IsRequired();

        modelBuilder.Entity<VaghtNegar.Domain.Entities.MedicalVisitNote>()
            .HasOne<VaghtNegar.Domain.Entities.Appointment>()
            .WithMany()
            .HasForeignKey("AppointmentId")
            .OnDelete(DeleteBehavior.NoAction)
            .IsRequired();

    }
}
