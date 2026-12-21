using System.Security.Claims;
using DentalPractice.Application;

namespace DentalPractice.Api.Endpoints;

public static class EncounterWorkflowEndpoints
{
    public static IEndpointRouteBuilder MapEncounterWorkflowEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/v1/encounters", CreateEncounter).RequireAuthorization();
        app.MapPost("/api/v1/encounters/{id:guid}/revisions", CreateRevision).RequireAuthorization();
        app.MapPost("/api/v1/prescriptions", CreatePrescription).RequireAuthorization();
        app.MapPut("/api/v1/prescriptions/{id:guid}/draft", UpdateDraft).RequireAuthorization();
        app.MapPost("/api/v1/prescriptions/{id:guid}/review", Review).RequireAuthorization();
        app.MapPost("/api/v1/prescriptions/{id:guid}/reject", Reject).RequireAuthorization();
        app.MapPost("/api/v1/prescriptions/{id:guid}/approve", Approve).RequireAuthorization();
        app.MapPost("/api/v1/prescriptions/{id:guid}/amend", Amend).RequireAuthorization();
        app.MapGet("/api/v1/encounters", ListEncounters).RequireAuthorization();
        app.MapGet("/api/v1/encounters/{id:guid}", GetEncounter).RequireAuthorization();
        return app;
    }

    private static Task<IResult> CreateEncounter(CreateEncounterRequest request, ClaimsPrincipal user, IEncounterWorkflowService service, HttpContext context, CancellationToken ct)
        => ResultAsync(service.CreateEncounterAsync(user, request, context.Request.Headers["Idempotency-Key"].ToString(), context.TraceIdentifier, ct));
    private static Task<IResult> CreateRevision(Guid id, CreateRevisionRequest request, ClaimsPrincipal user, IEncounterWorkflowService service, HttpContext context, CancellationToken ct)
        => ResultAsync(service.CreateRevisionAsync(user, id, request, context.Request.Headers["Idempotency-Key"].ToString(), context.TraceIdentifier, ct));
    private static Task<IResult> CreatePrescription(CreatePrescriptionRequest request, ClaimsPrincipal user, IEncounterWorkflowService service, HttpContext context, CancellationToken ct)
        => ResultAsync(service.CreatePrescriptionAsync(user, request, context.Request.Headers["Idempotency-Key"].ToString(), context.TraceIdentifier, ct));
    private static Task<IResult> UpdateDraft(Guid id, UpdatePrescriptionDraftRequest request, ClaimsPrincipal user, IEncounterWorkflowService service, HttpContext context, CancellationToken ct)
        => ResultAsync(service.UpdatePrescriptionDraftAsync(user, id, request, context.Request.Headers["Idempotency-Key"].ToString(), context.TraceIdentifier, ct));
    private static Task<IResult> Review(Guid id, ReviewPrescriptionRequest request, ClaimsPrincipal user, IEncounterWorkflowService service, HttpContext context, CancellationToken ct)
        => ResultAsync(service.ReviewPrescriptionAsync(user, id, request, context.Request.Headers["Idempotency-Key"].ToString(), context.TraceIdentifier, ct));
    private static Task<IResult> Reject(Guid id, ReviewPrescriptionRequest request, ClaimsPrincipal user, IEncounterWorkflowService service, HttpContext context, CancellationToken ct)
        => ResultAsync(service.RejectPrescriptionAsync(user, id, request, context.Request.Headers["Idempotency-Key"].ToString(), context.TraceIdentifier, ct));
    private static Task<IResult> Approve(Guid id, ApprovePrescriptionRequest request, ClaimsPrincipal user, IEncounterWorkflowService service, HttpContext context, CancellationToken ct)
        => ResultAsync(service.ApprovePrescriptionAsync(user, id, request, context.Request.Headers["Idempotency-Key"].ToString(), context.TraceIdentifier, ct));
    private static Task<IResult> Amend(Guid id, AmendPrescriptionRequest request, ClaimsPrincipal user, IEncounterWorkflowService service, HttpContext context, CancellationToken ct)
        => ResultAsync(service.AmendPrescriptionAsync(user, id, request, context.Request.Headers["Idempotency-Key"].ToString(), context.TraceIdentifier, ct));
    private static async Task<IResult> ListEncounters(int? clinicId, Guid? patientRegistrationId, ClaimsPrincipal user, IEncounterWorkflowService service, CancellationToken ct)
    {
        if (!clinicId.HasValue || !patientRegistrationId.HasValue) return Results.BadRequest(new { error = "clinic_id_and_patient_registration_id_required" });
        return await ResultAsync(service.ListEncountersAsync(user, clinicId.Value, patientRegistrationId.Value, ct));
    }
    private static async Task<IResult> GetEncounter(Guid id, ClaimsPrincipal user, IEncounterWorkflowService service, CancellationToken ct)
        => await ResultAsync(service.GetEncounterAsync(user, id, ct));

    private static async Task<IResult> ResultAsync(Task<EncounterOperationResult> operation)
    {
        var result = await operation;
        if (!string.IsNullOrWhiteSpace(result.ErrorCode))
            return Results.Json(new { error = result.ErrorCode, payload = result.Payload }, statusCode: result.StatusCode);
        return Results.Json(result.Payload, statusCode: result.StatusCode);
    }
}
