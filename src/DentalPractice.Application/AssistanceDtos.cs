using System.Security.Claims;

namespace DentalPractice.Application;

/// <summary>Starts a run against a dentist-confirmed encounter revision.</summary>
public sealed record CreateAssistanceRunRequest(
    Guid SourceRevisionId,
    int ExpectedEncounterVersion,
    string TaskType,
    bool DentistConfirmedSource,
    string SourceLocale);

/// <summary>Selects proposal fields for clinician-controlled transfer.</summary>
public sealed record TransferAssistanceFieldsRequest(
    int ExpectedEncounterVersion,
    IReadOnlyList<string> SelectedFields);

/// <summary>Rejects a proposal using a non-clinical reason code.</summary>
public sealed record RejectAssistanceDraftRequest(
    int ExpectedEncounterVersion,
    string ReasonCode);

/// <summary>Describes the active clinic assistance profile and its configured limits.</summary>
public sealed record AssistanceProfileStatusDto(
    Guid Id,
    string Provider,
    string Model,
    string PolicyVersion,
    bool IsEnabled,
    bool MedicationLiteralTransferEnabled,
    int TimeoutSeconds,
    int MaxInputChars,
    int MaxOutputChars,
    int MaxRunsPerEncounter,
    string ConfigurationState);

public sealed record AssistanceOperationResult(int StatusCode, string? ErrorCode, object? Payload);

/// <summary>Returns run metadata and the associated reviewable proposal.</summary>
public sealed record AssistanceRunDto(
    Guid Id,
    Guid EncounterId,
    Guid SourceRevisionId,
    int SourceRevisionNumber,
    int EncounterVersion,
    string SourceTextHash,
    string SourceLocale,
    string TaskType,
    string Provider,
    string Model,
    string PolicyVersion,
    string State,
    int? LatencyMs,
    string? RedactedErrorCode,
    int OutOfScopeAttemptCount,
    int AbstentionCount,
    AssistanceDraftDto? Draft,
    DateTimeOffset CreatedAtUtc);

/// <summary>Returns proposed fields, source references, ambiguities, and review state.</summary>
public sealed record AssistanceDraftDto(
    Guid Id,
    Guid RunId,
    string TaskType,
    object AllowedFields,
    object SourceRefs,
    object Ambiguities,
    string ReviewStatus,
    DateTimeOffset CreatedAtUtc);

public sealed record AssistanceSourceField(string FieldKey, string Text, int StartCodePoint, int EndCodePoint);

public sealed record AssistanceFieldCopy(string FieldKey, string Text);

public sealed record ApplyAssistanceFieldsRequest(
    int ExpectedEncounterVersion,
    Guid SourceRevisionId,
    string SourceTextHash,
    IReadOnlyList<AssistanceFieldCopy> Fields);

public interface IAssistanceService
{
    Task<AssistanceOperationResult> GetStatusAsync(
        ClaimsPrincipal user,
        int clinicId,
        string correlationId,
        CancellationToken cancellationToken);

    Task<AssistanceOperationResult> CreateRunAsync(
        ClaimsPrincipal user,
        Guid encounterId,
        CreateAssistanceRunRequest request,
        string correlationId,
        CancellationToken cancellationToken);

    Task<AssistanceOperationResult> GetRunAsync(
        ClaimsPrincipal user,
        Guid runId,
        string correlationId,
        CancellationToken cancellationToken);

    Task<AssistanceOperationResult> AcceptNoteFieldsAsync(
        ClaimsPrincipal user,
        Guid draftId,
        TransferAssistanceFieldsRequest request,
        string correlationId,
        CancellationToken cancellationToken);

    Task<AssistanceOperationResult> ReviewLiteralFieldsAsync(
        ClaimsPrincipal user,
        Guid draftId,
        TransferAssistanceFieldsRequest request,
        string correlationId,
        CancellationToken cancellationToken);

    Task<AssistanceOperationResult> RejectDraftAsync(
        ClaimsPrincipal user,
        Guid draftId,
        RejectAssistanceDraftRequest request,
        string correlationId,
        CancellationToken cancellationToken);
}
