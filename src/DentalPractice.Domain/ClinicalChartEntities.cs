namespace DentalPractice.Domain;

public sealed class PatientRegistration
{
    public Guid Id { get; set; }
    public int ClinicId { get; set; }
    public Guid? PatientIdentityId { get; set; }
    public string ChartRef { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public DateOnly? DateOfBirth { get; set; }
    public string? OperationalPhone { get; set; }
    public Guid RegisteredByPrincipalId { get; set; }
    public AllergyStatus AllergyStatus { get; set; } = AllergyStatus.Unknown;
    public AllergyStatusSource AllergyStatusSource { get; set; } = AllergyStatusSource.None;
    public AllergyStatusVerificationState AllergyStatusVerificationState { get; set; } = AllergyStatusVerificationState.NotAssessed;
    public int Version { get; set; } = 1;
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }

    public Clinic? Clinic { get; set; }
    public PatientIdentity? PatientIdentity { get; set; }
}

public sealed class ClinicPatientCareGrant
{
    public Guid Id { get; set; }
    public int ClinicId { get; set; }
    public Guid PatientRegistrationId { get; set; }
    public Guid DentistProfileId { get; set; }
    public CareGrantStatus Status { get; set; } = CareGrantStatus.Active;
    public string Purpose { get; set; } = "direct_care";
    public Guid GrantedByPrincipalId { get; set; }
    public DateTimeOffset GrantedAtUtc { get; set; }
    public Guid? RevokedByPrincipalId { get; set; }
    public DateTimeOffset? RevokedAtUtc { get; set; }
    public int Version { get; set; } = 1;

    public Clinic? Clinic { get; set; }
    public PatientRegistration? PatientRegistration { get; set; }
    public DentistProfile? DentistProfile { get; set; }
}

public sealed class HistoryEntry
{
    public Guid Id { get; set; }
    public int ClinicId { get; set; }
    public Guid PatientRegistrationId { get; set; }
    public HistoryEntryType Type { get; set; }
    public ClinicalProvenanceSource Source { get; set; }
    public string Statement { get; set; } = string.Empty;
    public Guid EnteredByPrincipalId { get; set; }
    public string EnteredByRole { get; set; } = string.Empty;
    public ClinicalVerificationState VerificationState { get; set; } = ClinicalVerificationState.Unverified;
    public Guid? SupersedesEntryId { get; set; }
    public DateTimeOffset EffectiveAtUtc { get; set; }
    public DateTimeOffset RecordedAtUtc { get; set; }
    public Guid? VerifiedByPrincipalId { get; set; }
    public DateTimeOffset? VerifiedAtUtc { get; set; }
    public string? VerificationNote { get; set; }

    public Clinic? Clinic { get; set; }
    public PatientRegistration? PatientRegistration { get; set; }
    public HistoryEntry? SupersedesEntry { get; set; }
}

public sealed class AllergyRecord
{
    public Guid Id { get; set; }
    public int ClinicId { get; set; }
    public Guid PatientRegistrationId { get; set; }
    public AllergyAssertionType AssertionType { get; set; }
    public string? Allergen { get; set; }
    public string? ReactionSummary { get; set; }
    public string? ReportedSeverityLabel { get; set; }
    public ClinicalProvenanceSource Source { get; set; }
    public Guid EnteredByPrincipalId { get; set; }
    public ClinicalVerificationState VerificationState { get; set; } = ClinicalVerificationState.Unverified;
    public Guid? SupersedesAllergyRecordId { get; set; }
    public DateTimeOffset EffectiveAtUtc { get; set; }
    public DateTimeOffset RecordedAtUtc { get; set; }
    public Guid? VerifiedByPrincipalId { get; set; }
    public DateTimeOffset? VerifiedAtUtc { get; set; }
    public string? VerificationNote { get; set; }
    public Guid? HistoryEntryId { get; set; }

    public Clinic? Clinic { get; set; }
    public PatientRegistration? PatientRegistration { get; set; }
    public AllergyRecord? SupersedesAllergyRecord { get; set; }
    public HistoryEntry? HistoryEntry { get; set; }
}

public sealed class VerificationEvent
{
    public long Id { get; set; }
    public int ClinicId { get; set; }
    public Guid PatientRegistrationId { get; set; }
    public string Action { get; set; } = string.Empty;
    public Guid? HistoryEntryId { get; set; }
    public Guid? AllergyRecordId { get; set; }
    public Guid? SupersedesEntryId { get; set; }
    public ClinicalVerificationState VerificationState { get; set; }
    public ClinicalProvenanceSource Source { get; set; }
    public int RegistrationVersion { get; set; }
    public Guid ActorPrincipalId { get; set; }
    public string ActorRole { get; set; } = string.Empty;
    public string? VerificationNote { get; set; }
    public DateTimeOffset OccurredAtUtc { get; set; }

    public Clinic? Clinic { get; set; }
    public PatientRegistration? PatientRegistration { get; set; }
}
