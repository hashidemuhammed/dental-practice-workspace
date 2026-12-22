using System.Security.Claims;

namespace DentalPractice.Application;

public sealed record RenderApprovedPrescriptionRequest(string Locale = "en-ml");

public sealed record DocumentStatusDto(
    Guid Id,
    string Status,
    string Locale,
    string TemplateVersion,
    string? Digest,
    int AttemptCount,
    string? ErrorCode);

public sealed record PatientDocumentDto(
    Guid Id,
    string Status,
    string Locale,
    string TemplateVersion,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? ReadyAtUtc);

public sealed record DocumentOperationResult(int StatusCode, string? ErrorCode, object? Payload);

public sealed record DocumentDownloadResult(
    int StatusCode,
    string? ErrorCode,
    Stream? Content,
    string? FileName);

public interface IProtectedDocumentService
{
    Task<DocumentOperationResult> EnqueueAsync(ClaimsPrincipal user, Guid prescriptionId, RenderApprovedPrescriptionRequest request, string correlationId, CancellationToken cancellationToken);
    Task<DocumentOperationResult> GetStatusAsync(ClaimsPrincipal user, Guid documentId, string correlationId, CancellationToken cancellationToken);
    Task<DocumentOperationResult> ListPatientDocumentsAsync(ClaimsPrincipal user, string correlationId, CancellationToken cancellationToken);
    Task<DocumentDownloadResult> DownloadAsync(ClaimsPrincipal user, Guid documentId, string correlationId, CancellationToken cancellationToken);
}
