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
    public DbSet<AvailabilityRule> AvailabilityRules => Set<AvailabilityRule>();
    public DbSet<Appointment> Appointments => Set<Appointment>();
    public DbSet<SlotClaim> SlotClaims => Set<SlotClaim>();
    public DbSet<AppointmentEvent> AppointmentEvents => Set<AppointmentEvent>();
    public DbSet<IdempotencyRecord> IdempotencyRecords => Set<IdempotencyRecord>();
    public DbSet<PatientRegistration> PatientRegistrations => Set<PatientRegistration>();
    public DbSet<ClinicPatientCareGrant> ClinicPatientCareGrants => Set<ClinicPatientCareGrant>();
    public DbSet<HistoryEntry> HistoryEntries => Set<HistoryEntry>();
    public DbSet<AllergyRecord> AllergyRecords => Set<AllergyRecord>();
    public DbSet<VerificationEvent> VerificationEvents => Set<VerificationEvent>();
    public DbSet<Encounter> Encounters => Set<Encounter>();
    public DbSet<EncounterRevision> EncounterRevisions => Set<EncounterRevision>();
    public DbSet<PrescriptionDraft> PrescriptionDrafts => Set<PrescriptionDraft>();
    public DbSet<ClinicianMedicationLine> ClinicianMedicationLines => Set<ClinicianMedicationLine>();
    public DbSet<PrescriptionValidationFlag> PrescriptionValidationFlags => Set<PrescriptionValidationFlag>();
    public DbSet<ApprovalSnapshot> ApprovalSnapshots => Set<ApprovalSnapshot>();
    public DbSet<DocumentAsset> DocumentAssets => Set<DocumentAsset>();
    public DbSet<DocumentRenderJob> DocumentRenderJobs => Set<DocumentRenderJob>();
    public DbSet<AccessAudit> AccessAudits => Set<AccessAudit>();
    public DbSet<AmendmentLink> AmendmentLinks => Set<AmendmentLink>();
    public DbSet<AssistanceProfile> AssistanceProfiles => Set<AssistanceProfile>();
    public DbSet<AssistanceRun> AssistanceRuns => Set<AssistanceRun>();
    public DbSet<AssistanceDraft> AssistanceDrafts => Set<AssistanceDraft>();
    public DbSet<AssistanceAuditEvent> AssistanceAuditEvents => Set<AssistanceAuditEvent>();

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

        builder.Entity<AvailabilityRule>(entity =>
        {
            entity.ToTable("AvailabilityRules");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.LocalTimezone).HasMaxLength(64).IsRequired();
            entity.Property(x => x.WorkingHoursJson).IsRequired();
            entity.Property(x => x.SlotDurationMinutes).IsRequired();
            entity.Property(x => x.IsActive).IsRequired();
            entity.HasIndex(x => new { x.ClinicId, x.DentistId, x.EffectiveFromUtc });

            entity.HasOne(x => x.Clinic)
                .WithMany()
                .HasForeignKey(x => x.ClinicId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(x => x.Dentist)
                .WithMany()
                .HasForeignKey(x => x.DentistId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<Appointment>(entity =>
        {
            entity.ToTable("Appointments");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Status)
                .HasConversion<string>()
                .HasMaxLength(32)
                .IsRequired();
            entity.Property(x => x.Version).IsConcurrencyToken().IsRequired();
            entity.Property(x => x.ReasonCode).HasMaxLength(64);
            entity.HasIndex(x => new { x.ClinicId, x.StartUtc });
            entity.HasIndex(x => new { x.PatientIdentityId, x.StartUtc });
            entity.HasIndex(x => new { x.DentistId, x.StartUtc });

            entity.HasOne(x => x.Clinic)
                .WithMany()
                .HasForeignKey(x => x.ClinicId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(x => x.Dentist)
                .WithMany()
                .HasForeignKey(x => x.DentistId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(x => x.PatientIdentity)
                .WithMany()
                .HasForeignKey(x => x.PatientIdentityId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<SlotClaim>(entity =>
        {
            entity.ToTable("SlotClaims");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.IsActive).IsRequired();
            entity.HasIndex(x => new { x.ClinicId, x.DentistId, x.StartUtc })
                .IsUnique()
                .HasFilter("[IsActive] = 1");
            entity.HasIndex(x => new { x.ClinicId, x.DentistId, x.EndUtc })
                .IsUnique()
                .HasFilter("[IsActive] = 1");

            entity.HasOne(x => x.Clinic)
                .WithMany()
                .HasForeignKey(x => x.ClinicId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(x => x.Dentist)
                .WithMany()
                .HasForeignKey(x => x.DentistId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(x => x.Appointment)
                .WithMany()
                .HasForeignKey(x => x.AppointmentId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<AppointmentEvent>(entity =>
        {
            entity.ToTable("AppointmentEvents");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).UseIdentityColumn();
            entity.Property(x => x.EventType).HasMaxLength(64).IsRequired();
            entity.Property(x => x.FromStatus).HasMaxLength(32);
            entity.Property(x => x.ToStatus).HasMaxLength(32).IsRequired();
            entity.Property(x => x.ReasonCode).HasMaxLength(64);
            entity.HasIndex(x => new { x.AppointmentId, x.Id });
            entity.HasIndex(x => new { x.ClinicId, x.OccurredAtUtc });

            entity.HasOne(x => x.Appointment)
                .WithMany()
                .HasForeignKey(x => x.AppointmentId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(x => x.Clinic)
                .WithMany()
                .HasForeignKey(x => x.ClinicId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<IdempotencyRecord>(entity =>
        {
            entity.ToTable("IdempotencyRecords");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.ActorKey).HasMaxLength(128).IsRequired();
            entity.Property(x => x.Operation).HasMaxLength(64).IsRequired();
            entity.Property(x => x.IdempotencyKey).HasMaxLength(128).IsRequired();
            entity.Property(x => x.RequestHash).HasMaxLength(64);
            entity.Property(x => x.ResourceId).HasMaxLength(128).IsRequired();
            entity.Property(x => x.ResponseBodyJson).IsRequired();
            entity.HasIndex(x => new { x.ActorKey, x.Operation, x.IdempotencyKey }).IsUnique();
        });

        builder.Entity<PatientRegistration>(entity =>
        {
            entity.ToTable("PatientRegistrations");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.ChartRef).HasMaxLength(64).IsRequired();
            entity.Property(x => x.FullName).HasMaxLength(200).IsRequired();
            entity.Property(x => x.OperationalPhone).HasMaxLength(32);
            entity.Property(x => x.AllergyStatus).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(x => x.AllergyStatusSource).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(x => x.AllergyStatusVerificationState).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(x => x.Version).IsConcurrencyToken().IsRequired();

            entity.HasIndex(x => new { x.ClinicId, x.ChartRef }).IsUnique();
            entity.HasIndex(x => new { x.ClinicId, x.PatientIdentityId })
                .IsUnique()
                .HasFilter("[PatientIdentityId] IS NOT NULL");

            entity.HasOne(x => x.Clinic)
                .WithMany()
                .HasForeignKey(x => x.ClinicId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(x => x.PatientIdentity)
                .WithMany()
                .HasForeignKey(x => x.PatientIdentityId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<ClinicPatientCareGrant>(entity =>
        {
            entity.ToTable("ClinicPatientCareGrants");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(x => x.Purpose).HasMaxLength(64).IsRequired();
            entity.Property(x => x.Version).IsConcurrencyToken().IsRequired();

            entity.HasIndex(x => new { x.ClinicId, x.PatientRegistrationId, x.DentistProfileId })
                .IsUnique()
                .HasFilter("[Status] = N'Active' AND [RevokedAtUtc] IS NULL");

            entity.HasOne(x => x.Clinic)
                .WithMany()
                .HasForeignKey(x => x.ClinicId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(x => x.PatientRegistration)
                .WithMany()
                .HasForeignKey(x => x.PatientRegistrationId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(x => x.DentistProfile)
                .WithMany()
                .HasForeignKey(x => x.DentistProfileId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<HistoryEntry>(entity =>
        {
            entity.ToTable("HistoryEntries");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Type).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(x => x.Source).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(x => x.Statement).HasMaxLength(2000).IsRequired();
            entity.Property(x => x.EnteredByRole).HasMaxLength(64).IsRequired();
            entity.Property(x => x.VerificationState).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(x => x.VerificationNote).HasMaxLength(1000);

            entity.HasIndex(x => new { x.PatientRegistrationId, x.RecordedAtUtc });
            entity.HasIndex(x => x.SupersedesEntryId);

            entity.HasOne(x => x.Clinic)
                .WithMany()
                .HasForeignKey(x => x.ClinicId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(x => x.PatientRegistration)
                .WithMany()
                .HasForeignKey(x => x.PatientRegistrationId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(x => x.SupersedesEntry)
                .WithMany()
                .HasForeignKey(x => x.SupersedesEntryId)
                .OnDelete(DeleteBehavior.NoAction);
        });

        builder.Entity<AllergyRecord>(entity =>
        {
            entity.ToTable("AllergyRecords");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.AssertionType).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(x => x.Allergen).HasMaxLength(200);
            entity.Property(x => x.ReactionSummary).HasMaxLength(500);
            entity.Property(x => x.ReportedSeverityLabel).HasMaxLength(64);
            entity.Property(x => x.Source).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(x => x.VerificationState).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(x => x.VerificationNote).HasMaxLength(500);

            entity.HasIndex(x => new { x.PatientRegistrationId, x.RecordedAtUtc });
            entity.HasIndex(x => x.SupersedesAllergyRecordId);

            entity.HasOne(x => x.Clinic)
                .WithMany()
                .HasForeignKey(x => x.ClinicId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(x => x.PatientRegistration)
                .WithMany()
                .HasForeignKey(x => x.PatientRegistrationId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(x => x.SupersedesAllergyRecord)
                .WithMany()
                .HasForeignKey(x => x.SupersedesAllergyRecordId)
                .OnDelete(DeleteBehavior.NoAction);

            entity.HasOne(x => x.HistoryEntry)
                .WithMany()
                .HasForeignKey(x => x.HistoryEntryId)
                .OnDelete(DeleteBehavior.NoAction);
        });

        builder.Entity<VerificationEvent>(entity =>
        {
            entity.ToTable("VerificationEvents");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).UseIdentityColumn();
            entity.Property(x => x.Action).HasMaxLength(64).IsRequired();
            entity.Property(x => x.VerificationState).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(x => x.Source).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(x => x.ActorRole).HasMaxLength(64).IsRequired();
            entity.Property(x => x.VerificationNote).HasMaxLength(1000);

            entity.HasIndex(x => new { x.PatientRegistrationId, x.Id });

            entity.HasOne(x => x.Clinic)
                .WithMany()
                .HasForeignKey(x => x.ClinicId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(x => x.PatientRegistration)
                .WithMany()
                .HasForeignKey(x => x.PatientRegistrationId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<Encounter>(entity =>
        {
            entity.ToTable("Encounters");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(x => x.Version).IsConcurrencyToken().IsRequired();
            entity.HasIndex(x => new { x.ClinicId, x.PatientRegistrationId, x.CreatedAtUtc });
            entity.HasOne(x => x.Clinic).WithMany().HasForeignKey(x => x.ClinicId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.PatientRegistration).WithMany().HasForeignKey(x => x.PatientRegistrationId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.OwningDentist).WithMany().HasForeignKey(x => x.OwningDentistId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.CareGrant).WithMany().HasForeignKey(x => x.CareGrantId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<EncounterRevision>(entity =>
        {
            entity.ToTable("EncounterRevisions");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.SourceState).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(x => x.Findings).HasMaxLength(4000).IsRequired();
            entity.Property(x => x.PatientInstructions).HasMaxLength(4000).IsRequired();
            entity.Property(x => x.CorrectionReason).HasMaxLength(1000);
            entity.Property(x => x.ContentHash).HasMaxLength(64).IsRequired();
            entity.HasIndex(x => new { x.EncounterId, x.RevisionNumber }).IsUnique();
            entity.HasIndex(x => x.ContentHash);
            entity.HasOne(x => x.Encounter).WithMany().HasForeignKey(x => x.EncounterId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.SupersedesRevision).WithMany().HasForeignKey(x => x.SupersedesRevisionId).OnDelete(DeleteBehavior.NoAction);
            entity.HasOne<DentistProfile>().WithMany().HasForeignKey(x => x.AuthorDentistId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<PrescriptionDraft>(entity =>
        {
            entity.ToTable("PrescriptionDrafts");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(x => x.ClinicianNotes).HasMaxLength(4000).IsRequired();
            entity.Property(x => x.CorrectionReason).HasMaxLength(1000);
            entity.Property(x => x.Version).IsConcurrencyToken().IsRequired();
            entity.Property(x => x.ContentHash).HasMaxLength(64).IsRequired();
            entity.HasIndex(x => new { x.EncounterId, x.RevisionId });
            entity.HasIndex(x => x.RevisionId).IsUnique();
            entity.HasOne(x => x.Encounter).WithMany().HasForeignKey(x => x.EncounterId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.Revision).WithMany().HasForeignKey(x => x.RevisionId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<DentistProfile>().WithMany().HasForeignKey(x => x.AuthorDentistId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<ClinicianMedicationLine>(entity =>
        {
            entity.ToTable("ClinicianMedicationLines");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.SyntheticMedicationCode).HasMaxLength(64);
            entity.Property(x => x.SyntheticMedicationName).HasMaxLength(200);
            entity.Property(x => x.Dose).HasMaxLength(128);
            entity.Property(x => x.Frequency).HasMaxLength(128);
            entity.Property(x => x.Duration).HasMaxLength(128);
            entity.Property(x => x.Route).HasMaxLength(128);
            entity.Property(x => x.Instructions).HasMaxLength(1000);
            entity.HasIndex(x => new { x.PrescriptionDraftId, x.LineOrder }).IsUnique();
            entity.HasOne(x => x.PrescriptionDraft).WithMany().HasForeignKey(x => x.PrescriptionDraftId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<PrescriptionValidationFlag>(entity =>
        {
            entity.ToTable("PrescriptionValidationFlags");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.FieldKey).HasMaxLength(128).IsRequired();
            entity.Property(x => x.Severity).HasMaxLength(32).IsRequired();
            entity.Property(x => x.MessageCode).HasMaxLength(64).IsRequired();
            entity.HasIndex(x => new { x.PrescriptionDraftId, x.FieldKey }).IsUnique();
            entity.HasOne(x => x.PrescriptionDraft).WithMany().HasForeignKey(x => x.PrescriptionDraftId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<ApprovalSnapshot>(entity =>
        {
            entity.ToTable("ApprovalSnapshots", table =>
                table.HasCheckConstraint(
                    "CK_ApprovalSnapshots_ContentSnapshot",
                    "([HashSchemeVersion] IS NULL AND [ContentSnapshotJson] IS NULL AND [ContentDigest] IS NULL) OR ([HashSchemeVersion] = 1 AND [ContentSnapshotJson] IS NOT NULL AND [ContentDigest] IS NOT NULL AND LEN([ContentDigest]) = 64)"));
            entity.HasKey(x => x.Id);
            entity.Property(x => x.ReviewedHash).HasMaxLength(64).IsRequired();
            entity.Property(x => x.ContentSnapshotJson);
            entity.Property(x => x.ContentDigest).HasMaxLength(64);
            entity.HasIndex(x => new { x.RevisionId, x.PrescriptionDraftId }).IsUnique();
            entity.HasOne(x => x.Encounter).WithMany().HasForeignKey(x => x.EncounterId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.Revision).WithMany().HasForeignKey(x => x.RevisionId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.PrescriptionDraft).WithMany().HasForeignKey(x => x.PrescriptionDraftId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<DentistProfile>().WithMany().HasForeignKey(x => x.AuthorizedDentistId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<DocumentAsset>(entity =>
        {
            entity.ToTable("DocumentAssets", table =>
            {
                table.UseSqlOutputClause(false);
                table.HasCheckConstraint("CK_DocumentAssets_ByteLength", "[ByteLength] IS NULL OR [ByteLength] > 0");
                table.HasCheckConstraint("CK_DocumentAssets_ReadyDigest", "[Status] <> N'Ready' OR ([Digest] IS NOT NULL AND LEN([Digest]) = 64 AND [ByteLength] > 0 AND [ReadyAtUtc] IS NOT NULL)");
            });
            entity.HasKey(x => x.Id);
            entity.Property(x => x.TemplateVersion).HasMaxLength(32).IsRequired();
            entity.Property(x => x.Locale).HasMaxLength(16).IsRequired();
            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(x => x.Digest).HasMaxLength(64);
            entity.Property(x => x.PrivateKey).HasMaxLength(128).IsRequired();
            entity.HasIndex(x => new { x.ApprovalSnapshotId, x.TemplateVersion, x.Locale }).IsUnique();
            entity.HasIndex(x => new { x.ClinicId, x.Status, x.CreatedAtUtc });
            entity.HasIndex(x => x.PrivateKey).IsUnique();
            entity.HasOne(x => x.Clinic).WithMany().HasForeignKey(x => x.ClinicId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.ApprovalSnapshot).WithMany().HasForeignKey(x => x.ApprovalSnapshotId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<DocumentRenderJob>(entity =>
        {
            entity.ToTable("DocumentRenderJobs", table =>
            {
                table.UseSqlOutputClause(false);
                table.HasCheckConstraint("CK_DocumentRenderJobs_AttemptCount", "[AttemptCount] >= 0");
            });
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(x => x.LastErrorCode).HasMaxLength(64);
            entity.HasIndex(x => new { x.Status, x.LeaseExpiresAtUtc, x.CreatedAtUtc });
            entity.HasIndex(x => x.DocumentAssetId).IsUnique();
            entity.HasOne(x => x.DocumentAsset).WithOne().HasForeignKey<DocumentRenderJob>(x => x.DocumentAssetId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<AccessAudit>(entity =>
        {
            entity.ToTable("AccessAudits", table => table.UseSqlOutputClause(false));
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).UseIdentityColumn();
            entity.Property(x => x.ActorKey).HasMaxLength(128).IsRequired();
            entity.Property(x => x.ActorRole).HasMaxLength(64).IsRequired();
            entity.Property(x => x.Action).HasMaxLength(64).IsRequired();
            entity.Property(x => x.Outcome).HasMaxLength(32).IsRequired();
            entity.Property(x => x.CorrelationId).HasMaxLength(128).IsRequired();
            entity.HasIndex(x => new { x.ClinicId, x.Id });
            entity.HasIndex(x => x.DocumentAssetId);
            entity.HasOne<Clinic>().WithMany().HasForeignKey(x => x.ClinicId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<AmendmentLink>(entity =>
        {
            entity.ToTable("AmendmentLinks");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.CorrectionReason).HasMaxLength(1000).IsRequired();
            entity.HasIndex(x => new { x.OriginalRevisionId, x.NewRevisionId }).IsUnique();
            entity.HasOne<EncounterRevision>().WithMany().HasForeignKey(x => x.OriginalRevisionId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<EncounterRevision>().WithMany().HasForeignKey(x => x.NewRevisionId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<ApprovalSnapshot>().WithMany().HasForeignKey(x => x.OriginalApprovalSnapshotId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<DentistProfile>().WithMany().HasForeignKey(x => x.CreatedByDentistId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<AssistanceProfile>(entity =>
        {
            entity.ToTable("AssistanceProfiles", table =>
            {
                table.HasCheckConstraint("CK_AssistanceProfiles_Provider", "[Provider] IN (N'fixture', N'gemini')");
                table.HasCheckConstraint("CK_AssistanceProfiles_Budgets", "[TimeoutSeconds] BETWEEN 1 AND 120 AND [MaxInputChars] BETWEEN 1 AND 4000 AND [MaxOutputChars] BETWEEN 1 AND 6000 AND [MaxRunsPerEncounter] BETWEEN 1 AND 100");
            });
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Provider).HasMaxLength(16).IsRequired();
            entity.Property(x => x.Model).HasMaxLength(128).IsRequired();
            entity.Property(x => x.EndpointRef).HasMaxLength(256);
            entity.Property(x => x.SecretRef).HasMaxLength(128);
            entity.Property(x => x.PolicyVersion).HasMaxLength(64).IsRequired();
            entity.Property(x => x.Version).IsConcurrencyToken().IsRequired();
            entity.HasIndex(x => new { x.ClinicId, x.Provider }).IsUnique();
            entity.HasOne<Clinic>().WithMany().HasForeignKey(x => x.ClinicId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<AssistanceRun>(entity =>
        {
            entity.ToTable("AssistanceRuns", table =>
            {
                table.HasCheckConstraint("CK_AssistanceRuns_TaskType", "[TaskType] IN (N'ClericalWording', N'LiteralCapture')");
                table.HasCheckConstraint("CK_AssistanceRuns_SourceLocale", "[SourceLocale] IN (N'en', N'ml', N'en-ml')");
                table.HasCheckConstraint("CK_AssistanceRuns_State", "[State] IN (N'Pending', N'Succeeded', N'Abstained', N'Failed', N'Disabled', N'BudgetExhausted', N'Invalidated')");
                table.HasCheckConstraint("CK_AssistanceRuns_Metrics", "[OutOfScopeAttemptCount] >= 0 AND [AbstentionCount] >= 0 AND ([LatencyMs] IS NULL OR [LatencyMs] >= 0)");
                table.UseSqlOutputClause(false);
            });
            entity.HasKey(x => x.Id);
            entity.Property(x => x.SourceTextHash).HasMaxLength(64).IsRequired();
            entity.Property(x => x.SourceLocale).HasMaxLength(8).IsRequired();
            entity.Property(x => x.TaskType).HasMaxLength(32).IsRequired();
            entity.Property(x => x.InputScope).HasMaxLength(128).IsRequired();
            entity.Property(x => x.Provider).HasMaxLength(16).IsRequired();
            entity.Property(x => x.Model).HasMaxLength(128).IsRequired();
            entity.Property(x => x.PolicyVersion).HasMaxLength(64).IsRequired();
            entity.Property(x => x.BudgetSnapshot).IsRequired();
            entity.Property(x => x.State).HasMaxLength(32).IsRequired();
            entity.Property(x => x.RedactedErrorCode).HasMaxLength(64);
            entity.HasIndex(x => new { x.EncounterId, x.CreatedAtUtc });
            entity.HasIndex(x => new { x.ProfileId, x.CreatedAtUtc });
            entity.HasOne<Clinic>().WithMany().HasForeignKey(x => x.ClinicId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Encounter>().WithMany().HasForeignKey(x => x.EncounterId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<EncounterRevision>().WithMany().HasForeignKey(x => x.SourceRevisionId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<DentistProfile>().WithMany().HasForeignKey(x => x.ConfirmedByDentistId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<AssistanceProfile>().WithMany().HasForeignKey(x => x.ProfileId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<AssistanceDraft>(entity =>
        {
            entity.ToTable("AssistanceDrafts", table =>
            {
                table.HasCheckConstraint("CK_AssistanceDrafts_TaskType", "[TaskType] IN (N'ClericalWording', N'LiteralCapture')");
                table.HasCheckConstraint("CK_AssistanceDrafts_ReviewStatus", "[ReviewStatus] IN (N'PendingReview', N'PartiallyTransferred', N'Rejected', N'Invalidated')");
                table.UseSqlOutputClause(false);
            });
            entity.HasKey(x => x.Id);
            entity.Property(x => x.SourceTextHash).HasMaxLength(64).IsRequired();
            entity.Property(x => x.TaskType).HasMaxLength(32).IsRequired();
            entity.Property(x => x.AllowedFieldsJson).IsRequired();
            entity.Property(x => x.SourceRefsJson).IsRequired();
            entity.Property(x => x.AmbiguitiesJson).IsRequired();
            entity.Property(x => x.ReviewStatus).HasMaxLength(32).IsRequired();
            entity.HasIndex(x => x.RunId).IsUnique();
            entity.HasIndex(x => new { x.EncounterId, x.CreatedAtUtc });
            entity.HasOne<AssistanceRun>().WithMany().HasForeignKey(x => x.RunId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Clinic>().WithMany().HasForeignKey(x => x.ClinicId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Encounter>().WithMany().HasForeignKey(x => x.EncounterId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<EncounterRevision>().WithMany().HasForeignKey(x => x.SourceRevisionId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<DentistProfile>().WithMany().HasForeignKey(x => x.ReviewedByDentistId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<AssistanceAuditEvent>(entity =>
        {
            entity.ToTable("AssistanceAuditEvents", table => table.UseSqlOutputClause(false));
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).UseIdentityColumn();
            entity.Property(x => x.Action).HasMaxLength(48).IsRequired();
            entity.Property(x => x.Provider).HasMaxLength(16);
            entity.Property(x => x.Model).HasMaxLength(128);
            entity.Property(x => x.Disposition).HasMaxLength(32).IsRequired();
            entity.Property(x => x.OutcomeCode).HasMaxLength(64).IsRequired();
            entity.HasIndex(x => new { x.ClinicId, x.Id });
            entity.HasIndex(x => x.RunId);
            entity.HasIndex(x => x.DraftId);
            entity.HasOne<Clinic>().WithMany().HasForeignKey(x => x.ClinicId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Encounter>().WithMany().HasForeignKey(x => x.EncounterId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<AssistanceRun>().WithMany().HasForeignKey(x => x.RunId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<AssistanceDraft>().WithMany().HasForeignKey(x => x.DraftId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Principal>().WithMany().HasForeignKey(x => x.ActorPrincipalId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<AssistanceProfile>().WithMany().HasForeignKey(x => x.ProfileId).OnDelete(DeleteBehavior.Restrict);
        });
    }
}
