using System.Security.Claims;
using DentalPractice.Application;

namespace DentalPractice.Api.Endpoints;

public static class AssistanceEndpoints
{
    public static IEndpointRouteBuilder MapAssistanceEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/assistance/status", Status)
            .WithName("GetAssistanceStatus")
            .WithSummary("Read the clinic's bounded assistance profile.")
            .RequireAuthorization();
        app.MapPost("/api/v1/encounters/{id:guid}/assistance-runs", CreateRun)
            .WithName("CreateAssistanceRun")
            .WithSummary("Create a deterministic assistance proposal from a dentist-confirmed revision.")
            .RequireAuthorization();
        app.MapGet("/api/v1/assistance-runs/{id:guid}", GetRun)
            .WithName("GetAssistanceRun")
            .WithSummary("Read an assistance run and its reviewable proposal.")
            .RequireAuthorization();
        app.MapPost("/api/v1/drafts/{id:guid}/accept-note-fields", AcceptNoteFields)
            .WithName("AcceptAssistanceNoteFields")
            .WithSummary("Copy clinician-selected note fields into the normal editable encounter draft.")
            .RequireAuthorization();
        app.MapPost("/api/v1/drafts/{id:guid}/review-literal-fields", ReviewLiteralFields)
            .WithName("ReviewAssistanceLiteralFields")
            .WithSummary("Review and copy allowed literal source spans into the normal editable draft.")
            .RequireAuthorization();
        app.MapPost("/api/v1/drafts/{id:guid}/reject", RejectDraft)
            .WithName("RejectAssistanceDraft")
            .WithSummary("Reject an assistance proposal without changing encounter approval state.")
            .RequireAuthorization();
        return app;
    }

    private static Task<IResult> Status(
        int clinicId,
        ClaimsPrincipal user,
        IAssistanceService service,
        HttpContext context,
        CancellationToken cancellationToken)
        => ResultAsync(service.GetStatusAsync(user, clinicId, context.TraceIdentifier, cancellationToken));

    private static async Task<IResult> CreateRun(
        Guid id,
        CreateAssistanceRunRequest request,
        ClaimsPrincipal user,
        IAssistanceService service,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var result = await service.CreateRunAsync(user, id, request, context.TraceIdentifier, cancellationToken);
        if (result.ErrorCode is not null)
            return Results.Json(new { error = result.ErrorCode }, statusCode: result.StatusCode);
        if (result.Payload is not AssistanceRunDto run)
            return Results.Json(new { error = "assistance_run_unavailable" }, statusCode: 503);
        return Results.Created($"/api/v1/assistance-runs/{run.Id}", run);
    }

    private static Task<IResult> GetRun(
        Guid id,
        ClaimsPrincipal user,
        IAssistanceService service,
        HttpContext context,
        CancellationToken cancellationToken)
        => ResultAsync(service.GetRunAsync(user, id, context.TraceIdentifier, cancellationToken));

    private static Task<IResult> AcceptNoteFields(
        Guid id,
        TransferAssistanceFieldsRequest request,
        ClaimsPrincipal user,
        IAssistanceService service,
        HttpContext context,
        CancellationToken cancellationToken)
        => ResultAsync(service.AcceptNoteFieldsAsync(user, id, request, context.TraceIdentifier, cancellationToken));

    private static Task<IResult> ReviewLiteralFields(
        Guid id,
        TransferAssistanceFieldsRequest request,
        ClaimsPrincipal user,
        IAssistanceService service,
        HttpContext context,
        CancellationToken cancellationToken)
        => ResultAsync(service.ReviewLiteralFieldsAsync(user, id, request, context.TraceIdentifier, cancellationToken));

    private static Task<IResult> RejectDraft(
        Guid id,
        RejectAssistanceDraftRequest request,
        ClaimsPrincipal user,
        IAssistanceService service,
        HttpContext context,
        CancellationToken cancellationToken)
        => ResultAsync(service.RejectDraftAsync(user, id, request, context.TraceIdentifier, cancellationToken));

    private static async Task<IResult> ResultAsync(Task<AssistanceOperationResult> operation)
    {
        var result = await operation;
        if (result.ErrorCode is not null)
            return Results.Json(new { error = result.ErrorCode }, statusCode: result.StatusCode);
        return Results.Json(result.Payload, statusCode: result.StatusCode);
    }
}
