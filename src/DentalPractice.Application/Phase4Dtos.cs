namespace DentalPractice.Application;

public sealed record CreateEncounterRequest(
    int ClinicId,
    Guid PatientRegistrationId,
    string Findings,
    string PatientInstructions);

public sealed record CreateRevisionRequest(
    int ExpectedVersion,
    string Findings,
    string PatientInstructions,
    string? CorrectionReason = null);

public sealed record CreatePrescriptionRequest(
    Guid EncounterId,
    Guid RevisionId,
    string? ClinicianNotes,
    IReadOnlyList<MedicationLineRequest>? Lines);

public sealed record MedicationLineRequest(
    int LineOrder,
    string? SyntheticMedicationCode,
    string? SyntheticMedicationName,
    string? Dose,
    string? Frequency,
    string? Duration,
    string? Route,
    string? Instructions);

public sealed record UpdatePrescriptionDraftRequest(
    int ExpectedVersion,
    string? ClinicianNotes,
    IReadOnlyList<MedicationLineRequest>? Lines);

public sealed record ReviewPrescriptionRequest(
    int ExpectedVersion,
    string? CorrectionReason = null);

public sealed record ApprovePrescriptionRequest(
    int ExpectedVersion,
    string ExpectedHash);

public sealed record AmendPrescriptionRequest(
    int ExpectedVersion,
    string CorrectionReason,
    string Findings,
    string PatientInstructions,
    IReadOnlyList<MedicationLineRequest>? Lines);

public sealed record ValidationFlagDto(string FieldKey, string Severity, string MessageCode, bool IsResolved);

public sealed record MedicationLineDto(
    Guid Id, int LineOrder, string? SyntheticMedicationCode, string? SyntheticMedicationName,
    string? Dose, string? Frequency, string? Duration, string? Route, string? Instructions);

public sealed record EncounterRevisionDto(
    Guid Id, int RevisionNumber, string Status, string Findings, string PatientInstructions,
    string? CorrectionReason, Guid AuthorDentistId, string ContentHash, int ExpectedVersion,
    DateTimeOffset CreatedAtUtc, Guid? SupersedesRevisionId);

public sealed record PrescriptionDraftDto(
    Guid Id, Guid EncounterId, Guid RevisionId, string Status, Guid AuthorDentistId,
    string ClinicianNotes, int Version, string ContentHash, DateTimeOffset UpdatedAtUtc,
    IReadOnlyList<MedicationLineDto> Lines, IReadOnlyList<ValidationFlagDto> Flags);

public sealed record ApprovalSnapshotDto(
    Guid Id, Guid EncounterId, Guid RevisionId, Guid PrescriptionDraftId,
    Guid AuthorizedDentistId, string ReviewedHash, DateTimeOffset ApprovedAtUtc);

public sealed record AmendmentLinkDto(
    Guid Id, Guid OriginalRevisionId, Guid NewRevisionId, Guid OriginalApprovalSnapshotId,
    string CorrectionReason, Guid CreatedByDentistId, DateTimeOffset CreatedAtUtc);

public sealed record EncounterDto(
    Guid Id, int ClinicId, Guid PatientRegistrationId, Guid OwningDentistId, Guid CareGrantId,
    string Status, int Version, DateTimeOffset CreatedAtUtc, DateTimeOffset UpdatedAtUtc,
    IReadOnlyList<EncounterRevisionDto> Revisions, IReadOnlyList<PrescriptionDraftDto> Prescriptions,
    IReadOnlyList<ApprovalSnapshotDto> ApprovalSnapshots, IReadOnlyList<AmendmentLinkDto> AmendmentLinks);

public sealed record EncounterOperationResult(int StatusCode, string? ErrorCode, object? Payload);
