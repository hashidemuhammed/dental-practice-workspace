using System.Security.Claims;
using DentalPractice.Application;

namespace DentalPractice.Api.Endpoints;

public static class ClinicalChartEndpoints
{
    public static IEndpointRouteBuilder MapClinicalChartEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/v1/clinics/{clinicId:int}/care-grants", CreateCareGrantAsync)
            .RequireAuthorization();

        app.MapPost("/api/v1/clinics/{clinicId:int}/care-grants/{grantId:guid}/revoke", RevokeCareGrantAsync)
            .RequireAuthorization();

        app.MapGet("/api/v1/clinics/{clinicId:int}/care-grants", ListCareGrantsAsync)
            .RequireAuthorization();

        app.MapPost("/api/v1/clinic-patients", RegisterClinicPatientAsync)
            .RequireAuthorization();

        app.MapGet("/api/v1/clinic-patients", ListClinicPatientsAsync)
            .RequireAuthorization();

        app.MapGet("/api/v1/clinic-patients/{id:guid}/demographics", GetPatientDemographicsAsync)
            .RequireAuthorization();

        app.MapGet("/api/v1/clinic-patients/{id:guid}/chart", GetPatientChartAsync)
            .RequireAuthorization();

        app.MapPost("/api/v1/patient/history-reports", SubmitPatientHistoryReportAsync)
            .RequireAuthorization();

        app.MapGet("/api/v1/patient/registrations", ListMyPatientRegistrationsAsync)
            .RequireAuthorization();

        app.MapPost("/api/v1/chart/{id:guid}/verify", VerifyOrAmendChartAsync)
            .RequireAuthorization();

        app.MapGet("/api/v1/chart/{id:guid}/history", GetPatientChartHistoryAsync)
            .RequireAuthorization();

        return app;
    }

    private static async Task<IResult> CreateCareGrantAsync(
        int clinicId,
        CreateCareGrantRequest request,
        ClaimsPrincipal user,
        IClinicalChartService chartService,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var result = await chartService.CreateCareGrantAsync(user, clinicId, request, httpContext.TraceIdentifier, cancellationToken);
        return ToResult(result);
    }

    private static async Task<IResult> RevokeCareGrantAsync(
        int clinicId,
        Guid grantId,
        ClaimsPrincipal user,
        IClinicalChartService chartService,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var result = await chartService.RevokeCareGrantAsync(user, clinicId, grantId, httpContext.TraceIdentifier, cancellationToken);
        return ToResult(result);
    }

    private static async Task<IResult> ListCareGrantsAsync(
        int clinicId,
        ClaimsPrincipal user,
        IClinicalChartService chartService,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var result = await chartService.ListCareGrantsAsync(user, clinicId, httpContext.TraceIdentifier, cancellationToken);
        return ToResult(result);
    }

    private static async Task<IResult> RegisterClinicPatientAsync(
        RegisterClinicPatientRequest request,
        string? purpose,
        ClaimsPrincipal user,
        IClinicalChartService chartService,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var resolvedPurpose = ResolvePurpose(purpose, httpContext);
        var result = await chartService.RegisterClinicPatientAsync(user, request, resolvedPurpose, httpContext.TraceIdentifier, cancellationToken);
        return ToResult(result);
    }

    private static async Task<IResult> ListClinicPatientsAsync(
        int? clinicId,
        ClaimsPrincipal user,
        IClinicalChartService chartService,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        if (!clinicId.HasValue)
            return Results.BadRequest(new { error = "clinic_id_required" });

        var result = await chartService.ListClinicPatientsAsync(user, clinicId.Value, httpContext.TraceIdentifier, cancellationToken);
        return ToResult(result);
    }

    private static async Task<IResult> GetPatientDemographicsAsync(
        Guid id,
        string? purpose,
        ClaimsPrincipal user,
        IClinicalChartService chartService,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var resolvedPurpose = ResolvePurpose(purpose, httpContext);
        var result = await chartService.GetPatientDemographicsAsync(user, id, resolvedPurpose, httpContext.TraceIdentifier, cancellationToken);
        return ToResult(result);
    }

    private static async Task<IResult> GetPatientChartAsync(
        Guid id,
        string? purpose,
        ClaimsPrincipal user,
        IClinicalChartService chartService,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var resolvedPurpose = ResolvePurpose(purpose, httpContext);
        var result = await chartService.GetPatientChartAsync(user, id, resolvedPurpose, httpContext.TraceIdentifier, cancellationToken);
        return ToResult(result);
    }

    private static async Task<IResult> GetPatientChartHistoryAsync(
        Guid id,
        string? purpose,
        ClaimsPrincipal user,
        IClinicalChartService chartService,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var resolvedPurpose = ResolvePurpose(purpose, httpContext);
        var result = await chartService.GetPatientChartHistoryAsync(user, id, resolvedPurpose, httpContext.TraceIdentifier, cancellationToken);
        return ToResult(result);
    }

    private static async Task<IResult> SubmitPatientHistoryReportAsync(
        SubmitPatientHistoryReportRequest request,
        string? purpose,
        ClaimsPrincipal user,
        IClinicalChartService chartService,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var resolvedPurpose = ResolvePurpose(purpose, httpContext);
        var result = await chartService.SubmitPatientHistoryReportAsync(user, request, resolvedPurpose, httpContext.TraceIdentifier, cancellationToken);
        return ToResult(result);
    }

    private static async Task<IResult> ListMyPatientRegistrationsAsync(
        ClaimsPrincipal user,
        IClinicalChartService chartService,
        CancellationToken cancellationToken)
    {
        var result = await chartService.ListMyPatientRegistrationsAsync(user, cancellationToken);
        return ToResult(result);
    }

    private static async Task<IResult> VerifyOrAmendChartAsync(
        Guid id,
        ChartVerifyRequest request,
        string? purpose,
        ClaimsPrincipal user,
        IClinicalChartService chartService,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var resolvedPurpose = ResolvePurpose(purpose, httpContext);
        var result = await chartService.VerifyOrAmendChartAsync(user, id, request, resolvedPurpose, httpContext.TraceIdentifier, cancellationToken);
        return ToResult(result);
    }

    private static string? ResolvePurpose(string? queryPurpose, HttpContext httpContext)
    {
        if (!string.IsNullOrWhiteSpace(queryPurpose))
            return queryPurpose;

        return httpContext.Request.Headers.TryGetValue("X-Access-Purpose", out var headerValue)
            ? headerValue.ToString()
            : null;
    }

    private static IResult ToResult(ClinicalOperationResult result)
    {
        if (!string.IsNullOrWhiteSpace(result.ErrorCode))
            return Results.Json(new { error = result.ErrorCode }, statusCode: result.StatusCode);

        return Results.Json(result.Payload, statusCode: result.StatusCode);
    }
}
