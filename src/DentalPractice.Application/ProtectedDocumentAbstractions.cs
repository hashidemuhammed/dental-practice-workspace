namespace DentalPractice.Application;

public sealed record PdfRenderRequest(
    string ContentSnapshotJson,
    string Locale,
    string TemplateVersion,
    Guid? ApprovalSnapshotId = null,
    DateTimeOffset? ApprovedAtUtc = null,
    DateTimeOffset? ConsultationDateUtc = null);

public sealed record PdfRenderResult(byte[] Content);

public interface IPdfRenderer
{
    Task<PdfRenderResult> RenderAsync(PdfRenderRequest request, CancellationToken cancellationToken);
}

public interface IPrivateDocumentStorage
{
    Task WriteAsync(string privateKey, ReadOnlyMemory<byte> content, CancellationToken cancellationToken);
    Task<Stream?> OpenReadAsync(string privateKey, CancellationToken cancellationToken);
}
