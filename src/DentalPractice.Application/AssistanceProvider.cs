namespace DentalPractice.Application;

public sealed record AssistanceProviderContext(
    string Model,
    string SourceLocale,
    int MaxInputChars,
    int MaxOutputChars);

public sealed record ClericalWordingProviderRequest(
    AssistanceProviderContext Context,
    string SourceText,
    IReadOnlyList<AssistanceSourceField> SourceFields);

public sealed record ClericalWordingProviderResponse(
    int SchemaVersion,
    IReadOnlyDictionary<string, string> ProposedFields,
    IReadOnlyList<LiteralCaptureCandidate> Citations,
    IReadOnlyList<string> UnsupportedClaimFlags,
    int AbstentionCount,
    string? Disposition = null,
    string? ErrorCode = null);

public sealed record LiteralCaptureProviderRequest(
    AssistanceProviderContext Context,
    string SourceText,
    IReadOnlyList<AssistanceSourceField> SourceFields);

public sealed record LiteralCaptureCandidate(
    string FieldKey,
    int StartCodePoint,
    int EndCodePoint,
    bool IsAmbiguous,
    string? AmbiguityReason,
    string? ProviderText = null);

public sealed record LiteralCaptureProviderResponse(
    int SchemaVersion,
    IReadOnlyList<LiteralCaptureCandidate> Candidates,
    int AbstentionCount,
    string? Disposition = null,
    string? ErrorCode = null);

public interface IAssistanceProvider
{
    Task<ClericalWordingProviderResponse> ProposeClericalWordingAsync(
        ClericalWordingProviderRequest request,
        CancellationToken cancellationToken);

    Task<LiteralCaptureProviderResponse> CaptureLiteralFieldsAsync(
        LiteralCaptureProviderRequest request,
        CancellationToken cancellationToken);
}

public sealed class AssistanceProviderException(string redactedCode) : Exception(redactedCode)
{
    public string RedactedCode { get; } = redactedCode;
}
