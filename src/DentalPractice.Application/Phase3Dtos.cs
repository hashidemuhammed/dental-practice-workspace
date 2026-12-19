namespace DentalPractice.Application;

public sealed record RegisterClinicPatientRequest(
    int ClinicId,
    string ChartRef,
    string FullName,
    DateOnly? DateOfBirth = null,
    string? OperationalPhone = null,
    Guid? PatientIdentityId = null,
    string? Purpose = null);

public sealed record PatientDemographicsDto(
    Guid Id,
    int ClinicId,
    Guid? PatientIdentityId,
    string ChartRef,
    string FullName,
    DateOnly? DateOfBirth,
    string? OperationalPhone,
    int Version,
    DateTimeOffset CreatedAtUtc);

public sealed record CreateCareGrantRequest(
    Guid PatientRegistrationId,
    Guid DentistProfileId,
    string? Purpose = null);

public sealed record CareGrantDto(
    Guid GrantId,
    int ClinicId,
    Guid PatientRegistrationId,
    string ChartRef,
    Guid DentistProfileId,
    string Status,
    string Purpose,
    DateTimeOffset GrantedAtUtc,
    DateTimeOffset? RevokedAtUtc,
    int Version);

public sealed record SubmitPatientHistoryReportRequest(
    Guid PatientRegistrationId,
    string ReportKind,
    string? EntryType = null,
    string? Statement = null,
    string? Allergen = null,
    string? ReactionSummary = null,
    string? ReportedSeverityLabel = null,
    DateTimeOffset? EffectiveAtUtc = null,
    string? Purpose = null);

public sealed record PatientHistoryReportResultDto(
    Guid PatientRegistrationId,
    int RegistrationVersion,
    Guid HistoryEntryId,
    Guid? AllergyRecordId,
    string Source,
    string VerificationState,
    DateTimeOffset RecordedAtUtc);

public sealed record ChartVerifyRequest(
    int ExpectedVersion,
    string Action,
    Guid? TargetEntryId = null,
    Guid? TargetAllergyRecordId = null,
    string? VerificationNote = null,
    string? AmendedStatement = null,
    string? EntryType = null,
    string? AllergyAssertionType = null,
    string? Allergen = null,
    string? ReactionSummary = null,
    string? ReportedSeverityLabel = null,
    string? Purpose = null);

public sealed record AllergyRecordDto(
    Guid Id,
    string AssertionType,
    string? Allergen,
    string? ReactionSummary,
    string? ReportedSeverityLabel,
    string Source,
    string VerificationState,
    Guid? SupersedesAllergyRecordId,
    DateTimeOffset EffectiveAtUtc,
    DateTimeOffset RecordedAtUtc,
    Guid? VerifiedByPrincipalId,
    DateTimeOffset? VerifiedAtUtc,
    string? VerificationNote,
    Guid? HistoryEntryId);

public sealed record AllergyContextDto(
    string Status,
    string Source,
    string VerificationState,
    IReadOnlyList<AllergyRecordDto> Records);

public sealed record HistoryEntryDto(
    Guid Id,
    string Type,
    string Source,
    string EnteredByRole,
    Guid EnteredByPrincipalId,
    string VerificationState,
    DateTimeOffset EffectiveAtUtc,
    DateTimeOffset RecordedAtUtc,
    Guid? VerifiedByPrincipalId,
    DateTimeOffset? VerifiedAtUtc,
    string? VerificationNote,
    Guid? SupersedesEntryId,
    string Statement);

public sealed record VerificationEventDto(
    long Id,
    string Action,
    Guid? HistoryEntryId,
    Guid? AllergyRecordId,
    Guid? SupersedesEntryId,
    string VerificationState,
    string Source,
    int RegistrationVersion,
    Guid ActorPrincipalId,
    string ActorRole,
    string? VerificationNote,
    DateTimeOffset OccurredAtUtc);

public sealed record PatientChartDto(
    Guid PatientRegistrationId,
    int ClinicId,
    string ChartRef,
    string FullName,
    int Version,
    AllergyContextDto AllergyContext,
    IReadOnlyList<HistoryEntryDto> HistoryEntries,
    IReadOnlyList<string> Disclaimers);

public sealed record PatientChartHistoryDto(
    Guid PatientRegistrationId,
    int ClinicId,
    string ChartRef,
    int Version,
    AllergyContextDto AllergyContext,
    IReadOnlyList<HistoryEntryDto> HistoryEntries,
    IReadOnlyList<AllergyRecordDto> AllergyRecords,
    IReadOnlyList<VerificationEventDto> VerificationEvents,
    IReadOnlyList<string> Disclaimers);

public sealed record ClinicalOperationResult(
    int StatusCode,
    string? ErrorCode,
    object? Payload);
