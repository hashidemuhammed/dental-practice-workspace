namespace DentalPractice.Domain;

public sealed class Encounter
{
    public Guid Id { get; set; }
    public int ClinicId { get; set; }
    public Guid PatientRegistrationId { get; set; }
    public Guid OwningDentistId { get; set; }
    public Guid CareGrantId { get; set; }
    public EncounterWorkflowStatus Status { get; set; } = EncounterWorkflowStatus.Draft;
    public int Version { get; set; } = 1;
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }

    public Clinic? Clinic { get; set; }
    public PatientRegistration? PatientRegistration { get; set; }
    public DentistProfile? OwningDentist { get; set; }
    public ClinicPatientCareGrant? CareGrant { get; set; }
}

public sealed class EncounterRevision
{
    public Guid Id { get; set; }
    public Guid EncounterId { get; set; }
    public int RevisionNumber { get; set; }
    public EncounterWorkflowStatus SourceState { get; set; }
    public string Findings { get; set; } = string.Empty;
    public string PatientInstructions { get; set; } = string.Empty;
    public string? CorrectionReason { get; set; }
    public Guid AuthorDentistId { get; set; }
    public string ContentHash { get; set; } = string.Empty;
    public int ExpectedVersion { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
    public Guid? SupersedesRevisionId { get; set; }

    public Encounter? Encounter { get; set; }
    public EncounterRevision? SupersedesRevision { get; set; }
}

public sealed class PrescriptionDraft
{
    public Guid Id { get; set; }
    public Guid EncounterId { get; set; }
    public Guid RevisionId { get; set; }
    public EncounterWorkflowStatus Status { get; set; } = EncounterWorkflowStatus.Draft;
    public Guid AuthorDentistId { get; set; }
    public string ClinicianNotes { get; set; } = string.Empty;
    public string? CorrectionReason { get; set; }
    public int Version { get; set; } = 1;
    public string ContentHash { get; set; } = string.Empty;
    public DateTimeOffset UpdatedAtUtc { get; set; }

    public Encounter? Encounter { get; set; }
    public EncounterRevision? Revision { get; set; }
}

public sealed class ClinicianMedicationLine
{
    public Guid Id { get; set; }
    public Guid PrescriptionDraftId { get; set; }
    public int LineOrder { get; set; }
    public string? SyntheticMedicationCode { get; set; }
    public string? SyntheticMedicationName { get; set; }
    public string? Dose { get; set; }
    public string? Frequency { get; set; }
    public string? Duration { get; set; }
    public string? Route { get; set; }
    public string? Instructions { get; set; }

    public PrescriptionDraft? PrescriptionDraft { get; set; }
}

public sealed class PrescriptionValidationFlag
{
    public Guid Id { get; set; }
    public Guid PrescriptionDraftId { get; set; }
    public string FieldKey { get; set; } = string.Empty;
    public string Severity { get; set; } = "Required";
    public string MessageCode { get; set; } = string.Empty;
    public bool IsResolved { get; set; }

    public PrescriptionDraft? PrescriptionDraft { get; set; }
}

public sealed class ApprovalSnapshot
{
    public Guid Id { get; set; }
    public Guid EncounterId { get; set; }
    public Guid RevisionId { get; set; }
    public Guid PrescriptionDraftId { get; set; }
    public Guid AuthorizedDentistId { get; set; }
    public string ReviewedHash { get; set; } = string.Empty;
    public int? HashSchemeVersion { get; set; }
    public string? ContentSnapshotJson { get; set; }
    public string? ContentDigest { get; set; }
    public DateTimeOffset ApprovedAtUtc { get; set; }

    public Encounter? Encounter { get; set; }
    public EncounterRevision? Revision { get; set; }
    public PrescriptionDraft? PrescriptionDraft { get; set; }
}

public enum DocumentAssetStatus
{
    Queued = 1,
    Processing = 2,
    Ready = 3,
    Failed = 4,
    Superseded = 5
}

public enum DocumentRenderJobStatus
{
    Queued = 1,
    Processing = 2,
    Completed = 3,
    Failed = 4
}

public sealed class DocumentAsset
{
    public Guid Id { get; set; }
    public int ClinicId { get; set; }
    public Guid ApprovalSnapshotId { get; set; }
    public string TemplateVersion { get; set; } = string.Empty;
    public string Locale { get; set; } = string.Empty;
    public DocumentAssetStatus Status { get; set; } = DocumentAssetStatus.Queued;
    public string? Digest { get; set; }
    public long? ByteLength { get; set; }
    public string PrivateKey { get; set; } = string.Empty;
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset? ReadyAtUtc { get; set; }

    public Clinic? Clinic { get; set; }
    public ApprovalSnapshot? ApprovalSnapshot { get; set; }
}

public sealed class DocumentRenderJob
{
    public Guid Id { get; set; }
    public Guid DocumentAssetId { get; set; }
    public DocumentRenderJobStatus Status { get; set; } = DocumentRenderJobStatus.Queued;
    public int AttemptCount { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
    public DateTimeOffset? LeaseExpiresAtUtc { get; set; }
    public string? LastErrorCode { get; set; }

    public DocumentAsset? DocumentAsset { get; set; }
}

public sealed class AccessAudit
{
    public long Id { get; set; }
    public int? ClinicId { get; set; }
    public Guid? DocumentAssetId { get; set; }
    public string ActorKey { get; set; } = string.Empty;
    public string ActorRole { get; set; } = string.Empty;
    public string Action { get; set; } = string.Empty;
    public string Outcome { get; set; } = string.Empty;
    public string CorrelationId { get; set; } = string.Empty;
    public DateTimeOffset OccurredAtUtc { get; set; }
}

public sealed class AmendmentLink
{
    public Guid Id { get; set; }
    public Guid OriginalRevisionId { get; set; }
    public Guid NewRevisionId { get; set; }
    public Guid OriginalApprovalSnapshotId { get; set; }
    public string CorrectionReason { get; set; } = string.Empty;
    public Guid CreatedByDentistId { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
}
