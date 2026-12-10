using DentalPractice.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace DentalPractice.Infrastructure;

public sealed class DentalPracticeDbContext(DbContextOptions<DentalPracticeDbContext> options)
    : IdentityDbContext<Principal, IdentityRole<Guid>, Guid>(options)
{
    public DbSet<Clinic> Clinics => Set<Clinic>();
    public DbSet<Membership> Memberships => Set<Membership>();
    public DbSet<PatientIdentity> PatientIdentities => Set<PatientIdentity>();
    public DbSet<ClinicPatientGrant> ClinicPatientGrants => Set<ClinicPatientGrant>();
    public DbSet<DentistProfile> DentistProfiles => Set<DentistProfile>();
    public DbSet<ClinicSettingsVersion> ClinicSettingsVersions => Set<ClinicSettingsVersion>();
    public DbSet<AuditEvent> AuditEvents => Set<AuditEvent>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<Clinic>(entity =>
        {
            entity.ToTable("Clinics");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).ValueGeneratedNever();
            entity.Property(x => x.Code).HasMaxLength(32).IsRequired();
            entity.Property(x => x.Name).HasMaxLength(200).IsRequired();
            entity.Property(x => x.Town).HasMaxLength(100).IsRequired();
            entity.Property(x => x.Timezone).HasMaxLength(64).IsRequired();
            entity.HasIndex(x => x.Code).IsUnique();
        });

        builder.Entity<Principal>(entity =>
        {
            entity.Property(x => x.DisplayName).HasMaxLength(200).IsRequired();
            entity.Property(x => x.IsActive).IsRequired();
            entity.Property(x => x.CreatedAtUtc).IsRequired();
        });

        builder.Entity<Membership>(entity =>
        {
            entity.ToTable("Memberships");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Capability)
                .HasConversion<string>()
                .HasMaxLength(32)
                .IsRequired();
            entity.HasIndex(x => new { x.PrincipalId, x.ClinicId });
            entity.HasIndex(x => new { x.ClinicId, x.PrincipalId, x.Capability })
                .IsUnique()
                .HasFilter("[RevokedAtUtc] IS NULL");

            entity.HasOne(x => x.Clinic)
                .WithMany()
                .HasForeignKey(x => x.ClinicId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(x => x.Principal)
                .WithMany()
                .HasForeignKey(x => x.PrincipalId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<PatientIdentity>(entity =>
        {
            entity.ToTable("PatientIdentities");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.NormalizedLogin).HasMaxLength(256).IsRequired();
            entity.Property(x => x.FullName).HasMaxLength(200).IsRequired();
            entity.HasIndex(x => x.NormalizedLogin).IsUnique();
            entity.HasIndex(x => x.PrincipalId).IsUnique();

            entity.HasOne(x => x.Principal)
                .WithMany()
                .HasForeignKey(x => x.PrincipalId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<ClinicPatientGrant>(entity =>
        {
            entity.ToTable("ClinicPatientGrants");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Status)
                .HasConversion<string>()
                .HasMaxLength(32)
                .IsRequired();
            entity.HasIndex(x => new { x.ClinicId, x.PatientIdentityId })
                .IsUnique()
                .HasFilter("[RevokedAtUtc] IS NULL");

            entity.HasOne(x => x.Clinic)
                .WithMany()
                .HasForeignKey(x => x.ClinicId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(x => x.PatientIdentity)
                .WithMany()
                .HasForeignKey(x => x.PatientIdentityId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<DentistProfile>(entity =>
        {
            entity.ToTable("DentistProfiles");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.LicenseNumber).HasMaxLength(64).IsRequired();
            entity.Property(x => x.Specialty).HasMaxLength(100).IsRequired();
            entity.Property(x => x.WorkingHoursJson).IsRequired();
            entity.HasIndex(x => new { x.ClinicId, x.PrincipalId }).IsUnique();

            entity.HasOne(x => x.Clinic)
                .WithMany()
                .HasForeignKey(x => x.ClinicId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(x => x.Principal)
                .WithMany()
                .HasForeignKey(x => x.PrincipalId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<ClinicSettingsVersion>(entity =>
        {
            entity.ToTable("ClinicSettingsVersions");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.SettingsJson).IsRequired();
            entity.HasIndex(x => new { x.ClinicId, x.Version }).IsUnique();

            entity.HasOne(x => x.Clinic)
                .WithMany()
                .HasForeignKey(x => x.ClinicId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(x => x.UpdatedByPrincipal)
                .WithMany()
                .HasForeignKey(x => x.UpdatedByPrincipalId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<AuditEvent>(entity =>
        {
            entity.ToTable("AuditEvents");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).UseIdentityColumn();
            entity.Property(x => x.Action).HasMaxLength(100).IsRequired();
            entity.Property(x => x.ResourceType).HasMaxLength(100).IsRequired();
            entity.Property(x => x.ResourceId).HasMaxLength(128).IsRequired();
            entity.Property(x => x.Outcome).HasMaxLength(32).IsRequired();
            entity.Property(x => x.Reason).HasMaxLength(500).IsRequired();
            entity.Property(x => x.CorrelationId).HasMaxLength(128).IsRequired();
            entity.HasIndex(x => new { x.ClinicId, x.Id });
            entity.HasIndex(x => x.OccurredAtUtc);
        });
    }
}
