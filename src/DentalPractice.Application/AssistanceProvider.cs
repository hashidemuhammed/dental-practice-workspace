namespace DentalPractice.Application;

public sealed class AssistanceOptions
{
    public string Provider { get; set; } = "fixture";
    public string? GeminiModel { get; set; }
    public string? GeminiEndpointBase { get; set; }
    public int GeminiTimeoutSeconds { get; set; } = 15;
    public bool EnableLiveGemini { get; set; }
}

public sealed record AssistanceProviderResolution(
    IAssistanceProvider? Provider,
    string Model,
    int TimeoutSeconds,
    string ConfigurationState,
    string? DisabledReason);

public interface IAssistanceProviderResolver
{
    AssistanceProviderResolution Resolve(
        string profileProvider,
        string profileModel,
        string? endpointRef,
        string? secretRef,
        int profileTimeoutSeconds,
        bool profileEnabled);
}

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

public sealed class AssistanceProviderException(
    string redactedCode,
    string state = "Failed") : Exception(redactedCode)
{
    public string RedactedCode { get; } = redactedCode;
    public string State { get; } = state;
}
