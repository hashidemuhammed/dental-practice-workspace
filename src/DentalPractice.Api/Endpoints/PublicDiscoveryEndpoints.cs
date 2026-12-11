using System.Globalization;
using DentalPractice.Application;

namespace DentalPractice.Api.Endpoints;

public static class PublicDiscoveryEndpoints
{
    public static IEndpointRouteBuilder MapPublicDiscoveryEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/public/clinics", GetPublicClinicsAsync)
            .AllowAnonymous();

        app.MapGet("/api/v1/clinics/{id:int}/available-slots", GetAvailableSlotsAsync)
            .AllowAnonymous();

        return app;
    }

    private static async Task<IResult> GetPublicClinicsAsync(
        HttpContext httpContext,
        ISchedulingService schedulingService,
        CancellationToken cancellationToken)
    {
        // Reject any unexpected query parameters including user geolocation coordinates.
        foreach (var key in httpContext.Request.Query.Keys)
        {
            if (!string.Equals(key, "town", StringComparison.OrdinalIgnoreCase))
            {
                return Results.BadRequest(new { error = "unexpected_query_parameter" });
            }
        }

        var town = httpContext.Request.Query["town"].FirstOrDefault();
        var clinics = await schedulingService.GetPublicClinicsAsync(town, cancellationToken);
        return Results.Ok(clinics);
    }

    private static async Task<IResult> GetAvailableSlotsAsync(
        int id,
        HttpContext httpContext,
        ISchedulingService schedulingService,
        CancellationToken cancellationToken)
    {
        foreach (var key in httpContext.Request.Query.Keys)
        {
            if (!string.Equals(key, "date", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(key, "dentistId", StringComparison.OrdinalIgnoreCase))
            {
                return Results.BadRequest(new { error = "unexpected_query_parameter" });
            }
        }

        var rawDate = httpContext.Request.Query["date"].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(rawDate)
            || !DateOnly.TryParseExact(rawDate.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            return Results.BadRequest(new { error = "invalid_date" });
        }

        Guid? dentistId = null;
        var rawDentistId = httpContext.Request.Query["dentistId"].FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(rawDentistId))
        {
            if (!Guid.TryParse(rawDentistId.Trim(), out var parsedDentistId))
                return Results.BadRequest(new { error = "invalid_dentist_id" });

            dentistId = parsedDentistId;
        }

        var (statusCode, response, errorCode) = await schedulingService.GetAvailableSlotsAsync(
            id,
            date,
            dentistId,
            cancellationToken);

        if (statusCode != 200 || response is null)
            return Results.Json(new { error = errorCode ?? "not_found" }, statusCode: statusCode);

        return Results.Ok(response);
    }
}
