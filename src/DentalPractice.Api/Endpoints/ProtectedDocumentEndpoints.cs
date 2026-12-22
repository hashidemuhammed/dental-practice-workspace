using DentalPractice.Application;
using System.Security.Claims;

namespace DentalPractice.Api.Endpoints;

public static class ProtectedDocumentEndpoints
{
    public static IEndpointRouteBuilder MapProtectedDocumentEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/v1/approved-prescriptions/{id:guid}/render", Enqueue).RequireAuthorization();
        app.MapGet("/api/v1/documents/{id:guid}/status", Status).RequireAuthorization();
        app.MapGet("/api/v1/patient/documents", PatientDocuments).RequireAuthorization();
        app.MapGet("/api/v1/documents/{id:guid}/download", Download).RequireAuthorization();
        return app;
    }

    private static Task<IResult> Enqueue(
        Guid id,
        RenderApprovedPrescriptionRequest request,
        ClaimsPrincipal user,
        IProtectedDocumentService service,
        HttpContext context,
        CancellationToken cancellationToken)
        => ResultAsync(service.EnqueueAsync(user, id, request, context.TraceIdentifier, cancellationToken));

    private static Task<IResult> Status(
        Guid id,
        ClaimsPrincipal user,
        IProtectedDocumentService service,
        HttpContext context,
        CancellationToken cancellationToken)
        => ResultAsync(service.GetStatusAsync(user, id, context.TraceIdentifier, cancellationToken));

    private static Task<IResult> PatientDocuments(
        ClaimsPrincipal user,
        IProtectedDocumentService service,
        HttpContext context,
        CancellationToken cancellationToken)
        => ResultAsync(service.ListPatientDocumentsAsync(user, context.TraceIdentifier, cancellationToken));

    private static async Task<IResult> Download(
        Guid id,
        ClaimsPrincipal user,
        IProtectedDocumentService service,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var result = await service.DownloadAsync(user, id, context.TraceIdentifier, cancellationToken);
        if (result.ErrorCode is not null)
            return Results.Json(new { error = result.ErrorCode }, statusCode: result.StatusCode);

        context.Response.Headers.CacheControl = "private, no-store";
        context.Response.Headers.Pragma = "no-cache";
        context.Response.Headers["X-Content-Type-Options"] = "nosniff";
        context.Response.Headers["Content-Security-Policy"] = "sandbox; default-src 'none'";
        return Results.File(result.Content!, "application/pdf", result.FileName, enableRangeProcessing: false);
    }

    private static async Task<IResult> ResultAsync(Task<DocumentOperationResult> operation)
    {
        var result = await operation;
        if (result.ErrorCode is not null)
            return Results.Json(new { error = result.ErrorCode }, statusCode: result.StatusCode);
        return Results.Json(result.Payload, statusCode: result.StatusCode);
    }
}
