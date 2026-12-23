using DentalPractice.Domain;
using DentalPractice.Application;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace DentalPractice.Infrastructure;

public static class SyntheticFixtures
{
    public const string DemoPassword = "DemoClinic#2026!";

    public const string ClinicAAdminLogin = "admin.clinica";
    public const string ClinicAReceptionistLogin = "reception.clinica";
    public const string ClinicADentistLogin = "dentist.clinica";
    public const string DualClinicianLogin = "dual.clinician";
    public const string ClinicBAdminLogin = "admin.clinicb";
    public const string ClinicBDentistLogin = "dentist.clinicb";
    public const string PlatformReviewerLogin = "reviewer.platform";
    public const string PatientClinicALogin = "patient.clinica";
    public const string PatientClinicBLogin = "patient.clinicb";
}

public sealed class SyntheticSeeder(
    DentalPracticeDbContext dbContext,
    UserManager<Principal> userManager,
    IOptions<AssistanceOptions> assistanceOptions)
{
    public async Task SeedAsync(CancellationToken cancellationToken)
    {
        var utcNow = DateTimeOffset.UtcNow;

        await EnsureClinicAsync(1, "CLINIC-A", "Synthetic clinic A", "Northbridge", "Europe/London", 53.7997, -1.5492, cancellationToken);
        await EnsureClinicAsync(2, "CLINIC-B", "Synthetic clinic B", "Southport", "Europe/London", 53.6458, -3.0101, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);

        var adminA = await EnsurePrincipalAsync(SyntheticFixtures.ClinicAAdminLogin, "Alex Mercer (Clinic A Admin)", utcNow);
        var receptionA = await EnsurePrincipalAsync(SyntheticFixtures.ClinicAReceptionistLogin, "Riley Brooks (Clinic A Receptionist)", utcNow);
        var dentistA = await EnsurePrincipalAsync(SyntheticFixtures.ClinicADentistLogin, "Dr. Jordan Hayes (Clinic A Dentist)", utcNow);
        var dualClinician = await EnsurePrincipalAsync(SyntheticFixtures.DualClinicianLogin, "Dr. Morgan Patel (Dual-Clinic Staff)", utcNow);
        var adminB = await EnsurePrincipalAsync(SyntheticFixtures.ClinicBAdminLogin, "Casey Quinn (Clinic B Admin)", utcNow);
        var dentistB = await EnsurePrincipalAsync(SyntheticFixtures.ClinicBDentistLogin, "Dr. Avery Lin (Clinic B Dentist)", utcNow);
        var reviewer = await EnsurePrincipalAsync(SyntheticFixtures.PlatformReviewerLogin, "Taylor Vance (Platform Reviewer)", utcNow);
        var patientUserA = await EnsurePrincipalAsync(SyntheticFixtures.PatientClinicALogin, "Samira Vance", utcNow);
        var patientUserB = await EnsurePrincipalAsync(SyntheticFixtures.PatientClinicBLogin, "Devon Clark", utcNow);

        await EnsureMembershipAsync(1, adminA.Id, ClinicCapability.ClinicAdmin, utcNow, cancellationToken);
        await EnsureMembershipAsync(1, receptionA.Id, ClinicCapability.Receptionist, utcNow, cancellationToken);
        await EnsureMembershipAsync(1, dentistA.Id, ClinicCapability.Dentist, utcNow, cancellationToken);
        await EnsureMembershipAsync(1, dualClinician.Id, ClinicCapability.Dentist, utcNow, cancellationToken);
        await EnsureMembershipAsync(2, dualClinician.Id, ClinicCapability.Receptionist, utcNow, cancellationToken);
        await EnsureMembershipAsync(2, adminB.Id, ClinicCapability.ClinicAdmin, utcNow, cancellationToken);
        await EnsureMembershipAsync(2, dentistB.Id, ClinicCapability.Dentist, utcNow, cancellationToken);
        await EnsureMembershipAsync(1, reviewer.Id, ClinicCapability.PlatformReviewer, utcNow, cancellationToken);

        var profileDentistA = await EnsureDentistProfileAsync(
            1,
            dentistA.Id,
            "DEN-A-1001",
            "General Dentistry",
            """{"mon":"09:00-17:00","tue":"09:00-17:00","wed":"09:00-17:00","thu":"09:00-17:00","fri":"09:00-15:00"}""",
            cancellationToken);

        var profileDual = await EnsureDentistProfileAsync(
            1,
            dualClinician.Id,
            "DEN-DUAL-2001",
            "Restorative Dentistry",
            """{"mon":"08:30-13:00","wed":"08:30-16:30","fri":"08:30-13:00"}""",
            cancellationToken);

        var profileDentistB = await EnsureDentistProfileAsync(
            2,
            dentistB.Id,
            "DEN-B-3001",
            "Endodontics",
            """{"tue":"09:00-17:30","thu":"09:00-17:30","fri":"09:00-16:00"}""",
            cancellationToken);

        await dbContext.SaveChangesAsync(cancellationToken);

        await EnsureAvailabilityRuleAsync(1, profileDentistA, "Europe/London", cancellationToken);
        await EnsureAvailabilityRuleAsync(1, profileDual, "Europe/London", cancellationToken);
        await EnsureAvailabilityRuleAsync(2, profileDentistB, "Europe/London", cancellationToken);

        await EnsureClinicSettingsAsync(1, adminA.Id, """{"appointmentSlotMinutes":30,"allowSelfRegistration":true}""", utcNow, cancellationToken);
        await EnsureClinicSettingsAsync(2, adminB.Id, """{"appointmentSlotMinutes":30,"allowSelfRegistration":true}""", utcNow, cancellationToken);
        await EnsureAssistanceProfileAsync(1, utcNow, cancellationToken);
        await EnsureAssistanceProfileAsync(2, utcNow, cancellationToken);

        var patientIdentityA = await EnsurePatientIdentityAsync(patientUserA, "Samira Vance", utcNow, cancellationToken);
        var patientIdentityB = await EnsurePatientIdentityAsync(patientUserB, "Devon Clark", utcNow, cancellationToken);

        await EnsurePatientGrantAsync(1, patientIdentityA.Id, utcNow, cancellationToken);
        await EnsurePatientGrantAsync(2, patientIdentityB.Id, utcNow, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);

        var regA = await EnsurePatientRegistrationAsync(1, patientIdentityA.Id, "CHART-A-0001", "Samira Vance", new DateOnly(1991, 4, 12), "555-0101", receptionA.Id, utcNow, cancellationToken);
        var regB = await EnsurePatientRegistrationAsync(2, patientIdentityB.Id, "CHART-B-0001", "Devon Clark", new DateOnly(1987, 9, 23), "555-0202", dualClinician.Id, utcNow, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);

        await EnsureCareGrantAsync(1, regA.Id, profileDentistA.Id, adminA.Id, utcNow, cancellationToken);
        await EnsureCareGrantAsync(2, regB.Id, profileDentistB.Id, adminB.Id, utcNow, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);

        var syntheticCareGrantA = await dbContext.ClinicPatientCareGrants
            .AsNoTracking()
            .FirstAsync(g => g.ClinicId == 1 && g.PatientRegistrationId == regA.Id && g.DentistProfileId == profileDentistA.Id && g.Status == CareGrantStatus.Active, cancellationToken);
        await EnsureSyntheticEncounterCaseAsync(1, regA.Id, profileDentistA.Id, syntheticCareGrantA.Id, utcNow, cancellationToken);
    }

    private async Task EnsureClinicAsync(
        int id,
        string code,
        string name,
        string town,
        string timezone,
        double latitude,
        double longitude,
        CancellationToken cancellationToken)
    {
        var existing = await dbContext.Clinics.FirstOrDefaultAsync(c => c.Id == id, cancellationToken);
        if (existing is not null)
        {
            if (existing.Latitude == 0 && existing.Longitude == 0)
            {
                existing.Latitude = latitude;
                existing.Longitude = longitude;
            }
            return;
        }

        dbContext.Clinics.Add(new Clinic
        {
            Id = id,
            Code = code,
            Name = name,
            Town = town,
            Timezone = timezone,
            Latitude = latitude,
            Longitude = longitude,
            IsActive = true
        });
    }

    private async Task<Principal> EnsurePrincipalAsync(string username, string displayName, DateTimeOffset utcNow)
    {
        var existing = await userManager.FindByNameAsync(username);
        if (existing is not null)
            return existing;

        var principal = new Principal
        {
            Id = Guid.NewGuid(),
            UserName = username,
            DisplayName = displayName,
            IsActive = true,
            CreatedAtUtc = utcNow
        };

        var result = await userManager.CreateAsync(principal, SyntheticFixtures.DemoPassword);
        if (!result.Succeeded)
        {
            var errors = string.Join("; ", result.Errors.Select(e => e.Description));
            throw new InvalidOperationException($"Failed to seed synthetic principal '{username}': {errors}");
        }

        return principal;
    }

    private async Task EnsureMembershipAsync(
        int clinicId,
        Guid principalId,
        ClinicCapability capability,
        DateTimeOffset utcNow,
        CancellationToken cancellationToken)
    {
        var exists = await dbContext.Memberships.AnyAsync(
            m => m.ClinicId == clinicId
                && m.PrincipalId == principalId
                && m.Capability == capability
                && m.RevokedAtUtc == null,
            cancellationToken);

        if (exists)
            return;

        dbContext.Memberships.Add(new Membership
        {
            Id = Guid.NewGuid(),
            ClinicId = clinicId,
            PrincipalId = principalId,
            Capability = capability,
            ValidFromUtc = utcNow.AddMinutes(-1)
        });
    }

    private async Task<DentistProfile> EnsureDentistProfileAsync(
        int clinicId,
        Guid principalId,
        string licenseNumber,
        string specialty,
        string workingHoursJson,
        CancellationToken cancellationToken)
    {
        var existing = await dbContext.DentistProfiles.FirstOrDefaultAsync(
            d => d.ClinicId == clinicId && d.PrincipalId == principalId,
            cancellationToken);

        if (existing is not null)
            return existing;

        var profile = new DentistProfile
        {
            Id = Guid.NewGuid(),
            ClinicId = clinicId,
            PrincipalId = principalId,
            LicenseNumber = licenseNumber,
            Specialty = specialty,
            WorkingHoursJson = workingHoursJson,
            IsActive = true
        };
        dbContext.DentistProfiles.Add(profile);
        return profile;
    }

    private async Task EnsureAvailabilityRuleAsync(
        int clinicId,
        DentistProfile profile,
        string localTimezone,
        CancellationToken cancellationToken)
    {
        var exists = await dbContext.AvailabilityRules.AnyAsync(
            r => r.ClinicId == clinicId && r.DentistId == profile.Id && r.IsActive,
            cancellationToken);

        if (exists)
            return;

        dbContext.AvailabilityRules.Add(new AvailabilityRule
        {
            Id = Guid.NewGuid(),
            ClinicId = clinicId,
            DentistId = profile.Id,
            LocalTimezone = localTimezone,
            EffectiveFromUtc = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero),
            EffectiveToUtc = null,
            WorkingHoursJson = profile.WorkingHoursJson,
            SlotDurationMinutes = 30,
            IsActive = true
        });
    }

    private async Task EnsureClinicSettingsAsync(
        int clinicId,
        Guid updatedByPrincipalId,
        string settingsJson,
        DateTimeOffset utcNow,
        CancellationToken cancellationToken)
    {
        var exists = await dbContext.ClinicSettingsVersions.AnyAsync(
            s => s.ClinicId == clinicId && s.Version == 1,
            cancellationToken);

        if (exists)
            return;

        dbContext.ClinicSettingsVersions.Add(new ClinicSettingsVersion
        {
            Id = Guid.NewGuid(),
            ClinicId = clinicId,
            Version = 1,
            SettingsJson = settingsJson,
            UpdatedByPrincipalId = updatedByPrincipalId,
            CreatedAtUtc = utcNow
        });
    }

    private async Task EnsureAssistanceProfileAsync(int clinicId, DateTimeOffset utcNow, CancellationToken cancellationToken)
    {
        var selectedProvider = assistanceOptions.Value.Provider;
        var exists = await dbContext.AssistanceProfiles.AnyAsync(
            profile => profile.ClinicId == clinicId && profile.Provider == selectedProvider,
            cancellationToken);
        if (exists)
            return;

        dbContext.AssistanceProfiles.Add(new AssistanceProfile
        {
            Id = Guid.NewGuid(),
            ClinicId = clinicId,
            Provider = selectedProvider,
            Model = selectedProvider == "gemini"
                ? assistanceOptions.Value.GeminiModel ?? string.Empty
                : "deterministic-fixture-v1",
            EndpointRef = selectedProvider == "gemini" ? "GEMINI_ENDPOINT_BASE" : null,
            SecretRef = selectedProvider == "gemini" ? "GEMINI_API_KEY" : null,
            PolicyVersion = "p06-v1",
            Version = 1,
            IsEnabled = true,
            MedicationLiteralTransferEnabled = false,
            TimeoutSeconds = selectedProvider == "gemini"
                ? assistanceOptions.Value.GeminiTimeoutSeconds
                : 30,
            MaxInputChars = 4000,
            MaxOutputChars = 6000,
            MaxRunsPerEncounter = 10,
            CreatedAtUtc = utcNow,
            UpdatedAtUtc = utcNow
        });
    }

    private async Task<PatientIdentity> EnsurePatientIdentityAsync(
        Principal principal,
        string fullName,
        DateTimeOffset utcNow,
        CancellationToken cancellationToken)
    {
        var normalized = (principal.UserName ?? string.Empty).Trim().ToUpperInvariant();
        var existing = await dbContext.PatientIdentities.FirstOrDefaultAsync(
            p => p.PrincipalId == principal.Id || p.NormalizedLogin == normalized,
            cancellationToken);

        if (existing is not null)
            return existing;

        var identity = new PatientIdentity
        {
            Id = Guid.NewGuid(),
            PrincipalId = principal.Id,
            NormalizedLogin = normalized,
            FullName = fullName,
            CreatedAtUtc = utcNow
        };
        dbContext.PatientIdentities.Add(identity);
        return identity;
    }

    private async Task EnsurePatientGrantAsync(
        int clinicId,
        Guid patientIdentityId,
        DateTimeOffset utcNow,
        CancellationToken cancellationToken)
    {
        var exists = await dbContext.ClinicPatientGrants.AnyAsync(
            g => g.ClinicId == clinicId
                && g.PatientIdentityId == patientIdentityId
                && g.RevokedAtUtc == null,
            cancellationToken);

        if (exists)
            return;

        dbContext.ClinicPatientGrants.Add(new ClinicPatientGrant
        {
            Id = Guid.NewGuid(),
            ClinicId = clinicId,
            PatientIdentityId = patientIdentityId,
            Status = ClinicPatientGrantStatus.Active,
            GrantedAtUtc = utcNow
        });
    }

    private async Task<PatientRegistration> EnsurePatientRegistrationAsync(
        int clinicId,
        Guid patientIdentityId,
        string chartRef,
        string fullName,
        DateOnly? dateOfBirth,
        string? operationalPhone,
        Guid registeredByPrincipalId,
        DateTimeOffset utcNow,
        CancellationToken cancellationToken)
    {
        var existing = await dbContext.PatientRegistrations.FirstOrDefaultAsync(
            r => r.ClinicId == clinicId && (r.PatientIdentityId == patientIdentityId || r.ChartRef == chartRef),
            cancellationToken);
        if (existing is not null)
            return existing;

        var registration = new PatientRegistration
        {
            Id = Guid.NewGuid(),
            ClinicId = clinicId,
            PatientIdentityId = patientIdentityId,
            ChartRef = chartRef,
            FullName = fullName,
            DateOfBirth = dateOfBirth,
            OperationalPhone = operationalPhone,
            RegisteredByPrincipalId = registeredByPrincipalId,
            AllergyStatus = AllergyStatus.Unknown,
            AllergyStatusSource = AllergyStatusSource.None,
            AllergyStatusVerificationState = AllergyStatusVerificationState.NotAssessed,
            Version = 1,
            CreatedAtUtc = utcNow,
            UpdatedAtUtc = utcNow
        };
        dbContext.PatientRegistrations.Add(registration);
        return registration;
    }

    private async Task EnsureCareGrantAsync(
        int clinicId,
        Guid patientRegistrationId,
        Guid dentistProfileId,
        Guid grantedByPrincipalId,
        DateTimeOffset utcNow,
        CancellationToken cancellationToken)
    {
        var exists = await dbContext.ClinicPatientCareGrants.AnyAsync(
            g => g.ClinicId == clinicId
                && g.PatientRegistrationId == patientRegistrationId
                && g.DentistProfileId == dentistProfileId,
            cancellationToken);
        if (exists)
            return;

        dbContext.ClinicPatientCareGrants.Add(new ClinicPatientCareGrant
        {
            Id = Guid.NewGuid(),
            ClinicId = clinicId,
            PatientRegistrationId = patientRegistrationId,
            DentistProfileId = dentistProfileId,
            Status = CareGrantStatus.Active,
            Purpose = "direct_care",
            GrantedByPrincipalId = grantedByPrincipalId,
            GrantedAtUtc = utcNow,
            Version = 1
        });
    }

    private async Task EnsureSyntheticEncounterCaseAsync(
        int clinicId,
        Guid patientRegistrationId,
        Guid dentistProfileId,
        Guid careGrantId,
        DateTimeOffset utcNow,
        CancellationToken cancellationToken)
    {
        var exists = await dbContext.Encounters.AnyAsync(
            x => x.ClinicId == clinicId && x.PatientRegistrationId == patientRegistrationId,
            cancellationToken);
        if (exists)
            return;

        var encounter = new Encounter
        {
            Id = Guid.NewGuid(),
            ClinicId = clinicId,
            PatientRegistrationId = patientRegistrationId,
            OwningDentistId = dentistProfileId,
            CareGrantId = careGrantId,
            Status = EncounterWorkflowStatus.Draft,
            Version = 1,
            CreatedAtUtc = utcNow,
            UpdatedAtUtc = utcNow
        };
        dbContext.Encounters.Add(encounter);

        var revision = new EncounterRevision
        {
            Id = Guid.NewGuid(),
            EncounterId = encounter.Id,
            RevisionNumber = 1,
            SourceState = EncounterWorkflowStatus.Draft,
            Findings = "Synthetic academic encounter fixture",
            PatientInstructions = "Synthetic instructions only - no clinical guidance",
            AuthorDentistId = dentistProfileId,
            ContentHash = "synthetic-academic-placeholder",
            ExpectedVersion = 1,
            CreatedAtUtc = utcNow
        };
        dbContext.EncounterRevisions.Add(revision);

        var prescription = new PrescriptionDraft
        {
            Id = Guid.NewGuid(),
            EncounterId = encounter.Id,
            RevisionId = revision.Id,
            Status = EncounterWorkflowStatus.Draft,
            AuthorDentistId = dentistProfileId,
            ClinicianNotes = "Synthetic academic prescription fixture",
            Version = 1,
            ContentHash = "synthetic-academic-placeholder",
            UpdatedAtUtc = utcNow
        };
        dbContext.PrescriptionDrafts.Add(prescription);

        dbContext.ClinicianMedicationLines.Add(new ClinicianMedicationLine
        {
            Id = Guid.NewGuid(),
            PrescriptionDraftId = prescription.Id,
            LineOrder = 1,
            SyntheticMedicationCode = "SYN-ACADEMIC-001",
            SyntheticMedicationName = "Synthetic Academic Placeholder",
            Dose = "",
            Frequency = "",
            Duration = "",
            Route = "",
            Instructions = "No real medication or protocol"
        });
        await dbContext.SaveChangesAsync(cancellationToken);
    }
}
