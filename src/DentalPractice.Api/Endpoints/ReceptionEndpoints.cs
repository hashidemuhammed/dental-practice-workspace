using System.Globalization;
using System.Security.Claims;
using DentalPractice.Application;

namespace DentalPractice.Api.Endpoints;

public static class ReceptionEndpoints
{
    public static IEndpointRouteBuilder MapReceptionEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/reception/queue", GetQueueAsync)
            .RequireAuthorization();

        app.MapGet("/api/v1/reception/patients", GetPatientsAsync)
            .RequireAuthorization();

        return app;
    }

    private static async Task<IResult> GetPatientsAsync(
        int? clinicId,
        ClaimsPrincipal user,
        ISchedulingService schedulingService,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        if (!clinicId.HasValue)
            return Results.BadRequest(new { error = "clinic_id_required" });

        var (statusCode, patients, errorCode) = await schedulingService.GetClinicPatientsForReceptionAsync(
            user,
            clinicId.Value,
            httpContext.TraceIdentifier,
            cancellationToken);

        if (statusCode != 200 || patients is null)
            return Results.Json(new { error = errorCode ?? "forbidden" }, statusCode: statusCode);

        return Results.Ok(patients);
    }

    private static async Task<IResult> GetQueueAsync(
        int? clinicId,
        string? date,
        ClaimsPrincipal user,
        ISchedulingService schedulingService,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        if (!clinicId.HasValue)
            return Results.BadRequest(new { error = "clinic_id_required" });

        DateOnly? parsedDate = null;
        if (!string.IsNullOrWhiteSpace(date))
        {
            if (!DateOnly.TryParseExact(date.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var value))
                return Results.BadRequest(new { error = "invalid_date" });

            parsedDate = value;
        }

        var (statusCode, queue, errorCode) = await schedulingService.GetReceptionQueueAsync(
            user,
            clinicId.Value,
            parsedDate,
            httpContext.TraceIdentifier,
            cancellationToken);

        if (statusCode != 200 || queue is null)
            return Results.Json(new { error = errorCode ?? "forbidden" }, statusCode: statusCode);

        return Results.Ok(queue);
    }
}
