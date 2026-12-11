using System.Security.Claims;
using DentalPractice.Application;

namespace DentalPractice.Api.Endpoints;

public static class AppointmentEndpoints
{
    public static IEndpointRouteBuilder MapAppointmentEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/appointments")
            .RequireAuthorization();

        group.MapPost("", BookAsync);
        group.MapGet("/mine", GetMineAsync);
        group.MapGet("/{id:guid}", GetByIdAsync);
        group.MapPost("/{id:guid}/reschedule", RescheduleAsync);
        group.MapPost("/{id:guid}/cancel", CancelAsync);
        group.MapPost("/{id:guid}/check-in", CheckInAsync);

        return app;
    }

    private static async Task<IResult> BookAsync(
        BookAppointmentRequest request,
        ClaimsPrincipal user,
        ISchedulingService schedulingService,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var idempotencyKey = httpContext.Request.Headers["Idempotency-Key"].FirstOrDefault() ?? string.Empty;
        var result = await schedulingService.BookAppointmentAsync(
            user,
            request,
            idempotencyKey,
            httpContext.TraceIdentifier,
            cancellationToken);

        return ToJsonResult(result);
    }

    private static async Task<IResult> RescheduleAsync(
        Guid id,
        RescheduleAppointmentRequest request,
        ClaimsPrincipal user,
        ISchedulingService schedulingService,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var idempotencyKey = httpContext.Request.Headers["Idempotency-Key"].FirstOrDefault() ?? string.Empty;
        var result = await schedulingService.RescheduleAppointmentAsync(
            user,
            id,
            request,
            idempotencyKey,
            httpContext.TraceIdentifier,
            cancellationToken);

        return ToJsonResult(result);
    }

    private static async Task<IResult> CancelAsync(
        Guid id,
        CancelAppointmentRequest request,
        ClaimsPrincipal user,
        ISchedulingService schedulingService,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var idempotencyKey = httpContext.Request.Headers["Idempotency-Key"].FirstOrDefault() ?? string.Empty;
        var result = await schedulingService.CancelAppointmentAsync(
            user,
            id,
            request,
            idempotencyKey,
            httpContext.TraceIdentifier,
            cancellationToken);

        return ToJsonResult(result);
    }

    private static async Task<IResult> CheckInAsync(
        Guid id,
        CheckInAppointmentRequest request,
        ClaimsPrincipal user,
        ISchedulingService schedulingService,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var idempotencyKey = httpContext.Request.Headers["Idempotency-Key"].FirstOrDefault() ?? string.Empty;
        var result = await schedulingService.CheckInAppointmentAsync(
            user,
            id,
            request,
            idempotencyKey,
            httpContext.TraceIdentifier,
            cancellationToken);

        return ToJsonResult(result);
    }

    private static async Task<IResult> GetMineAsync(
        ClaimsPrincipal user,
        ISchedulingService schedulingService,
        CancellationToken cancellationToken)
    {
        var (statusCode, appointments, errorCode) = await schedulingService.GetMyAppointmentsAsync(user, cancellationToken);
        if (statusCode != 200 || appointments is null)
            return Results.Json(new { error = errorCode ?? "forbidden" }, statusCode: statusCode);

        return Results.Ok(appointments);
    }

    private static async Task<IResult> GetByIdAsync(
        Guid id,
        ClaimsPrincipal user,
        ISchedulingService schedulingService,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var (statusCode, appointment, errorCode) = await schedulingService.GetAppointmentAsync(
            user,
            id,
            httpContext.TraceIdentifier,
            cancellationToken);

        if (statusCode != 200 || appointment is null)
            return Results.Json(new { error = errorCode ?? "not_found" }, statusCode: statusCode);

        return Results.Ok(appointment);
    }

    private static IResult ToJsonResult(SchedulingOperationResult result) =>
        Results.Content(result.JsonBody, "application/json", statusCode: result.StatusCode);
}
