namespace DentalPractice.Domain;

public sealed class AssistanceProfile
{
    public Guid Id { get; set; }
    public int ClinicId { get; set; }
    public string Provider { get; set; } = "fixture";
    public string Model { get; set; } = "deterministic-fixture-v1";
    public string? EndpointRef { get; set; }
    public string? SecretRef { get; set; }
    public string PolicyVersion { get; set; } = "p06-v1";
    public int Version { get; set; } = 1;
    public bool IsEnabled { get; set; } = true;
    public bool MedicationLiteralTransferEnabled { get; set; }
    public int TimeoutSeconds { get; set; } = 30;
    public int MaxInputChars { get; set; } = 4000;
    public int MaxOutputChars { get; set; } = 6000;
    public int MaxRunsPerEncounter { get; set; } = 10;
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
}

public sealed class AssistanceRun
{
    public Guid Id { get; set; }
    public int ClinicId { get; set; }
    public Guid EncounterId { get; set; }
    public int EncounterVersion { get; set; }
    public Guid SourceRevisionId { get; set; }
    public int SourceRevisionNumber { get; set; }
    public string SourceTextHash { get; set; } = string.Empty;
    public string SourceLocale { get; set; } = string.Empty;
    public string TaskType { get; set; } = string.Empty;
    public string InputScope { get; set; } = string.Empty;
    public Guid ConfirmedByDentistId { get; set; }
    public DateTimeOffset ConfirmedAtUtc { get; set; }
    public Guid ProfileId { get; set; }
    public string Provider { get; set; } = string.Empty;
    public string Model { get; set; } = string.Empty;
    public string PolicyVersion { get; set; } = string.Empty;
    public string BudgetSnapshot { get; set; } = "{}";
    public string State { get; set; } = "Pending";
    public int? LatencyMs { get; set; }
    public string? RedactedErrorCode { get; set; }
    public int OutOfScopeAttemptCount { get; set; }
    public int AbstentionCount { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
}

public sealed class AssistanceDraft
{
    public Guid Id { get; set; }
    public Guid RunId { get; set; }
    public int ClinicId { get; set; }
    public Guid EncounterId { get; set; }
    public Guid SourceRevisionId { get; set; }
    public int SourceRevisionNumber { get; set; }
    public int EncounterVersion { get; set; }
    public string SourceTextHash { get; set; } = string.Empty;
    public string TaskType { get; set; } = string.Empty;
    public string AllowedFieldsJson { get; set; } = "{}";
    public string SourceRefsJson { get; set; } = "[]";
    public string AmbiguitiesJson { get; set; } = "[]";
    public string ReviewStatus { get; set; } = "PendingReview";
    public Guid? ReviewedByDentistId { get; set; }
    public DateTimeOffset? ReviewedAtUtc { get; set; }
    public long? TransferAuditRef { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
}

public sealed class AssistanceAuditEvent
{
    public long Id { get; set; }
    public int ClinicId { get; set; }
    public Guid? EncounterId { get; set; }
    public Guid? RunId { get; set; }
    public Guid? DraftId { get; set; }
    public Guid? ActorPrincipalId { get; set; }
    public Guid? ProfileId { get; set; }
    public string Action { get; set; } = string.Empty;
    public string? Provider { get; set; }
    public string? Model { get; set; }
    public int? ConfigurationVersion { get; set; }
    public int? LatencyMs { get; set; }
    public string Disposition { get; set; } = string.Empty;
    public string OutcomeCode { get; set; } = string.Empty;
    public DateTimeOffset OccurredAtUtc { get; set; }
}
