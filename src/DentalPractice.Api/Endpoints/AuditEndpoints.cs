using System.Security.Claims;
using DentalPractice.Application;
using DentalPractice.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace DentalPractice.Api.Endpoints;

public static class AuditEndpoints
{
    public static IEndpointRouteBuilder MapAuditEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/audit", GetAuditEventsAsync)
            .RequireAuthorization();

        return app;
    }

    private static async Task<IResult> GetAuditEventsAsync(
        int? clinicId,
        long? cursor,
        int? limit,
        ClaimsPrincipal user,
        IScopeAuthorizationService scopeAuth,
        DentalPracticeDbContext dbContext,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var scope = await scopeAuth.AuthorizeAuditReadAsync(
            user,
            clinicId,
            httpContext.TraceIdentifier,
            cancellationToken);

        if (!scope.IsAuthorized)
            return Results.Json(new { error = "forbidden" }, statusCode: scope.StatusCode);

        var pageSize = Math.Clamp(limit ?? 25, 1, 100);

        var query = dbContext.AuditEvents.AsNoTracking();

        if (!scope.IsPlatformReviewer)
        {
            query = query.Where(e => e.ClinicId.HasValue && scope.AuthorizedClinicIds.Contains(e.ClinicId.Value));
        }
        else if (clinicId.HasValue)
        {
            query = query.Where(e => e.ClinicId == clinicId.Value);
        }

        if (cursor.HasValue)
            query = query.Where(e => e.Id < cursor.Value);

        var rows = await query
            .OrderByDescending(e => e.Id)
            .Take(pageSize + 1)
            .Select(e => new AuditEventDto(
                e.Id,
                e.ClinicId,
                e.ActorPrincipalId,
                e.Action,
                e.ResourceType,
                e.ResourceId,
                e.Outcome,
                e.Reason,
                e.CorrelationId,
                e.OccurredAtUtc))
            .ToListAsync(cancellationToken);

        var hasMore = rows.Count > pageSize;
        var items = hasMore ? rows.Take(pageSize).ToList() : rows;
        long? nextCursor = hasMore ? items[^1].Id : null;

        return Results.Ok(new AuditPageResponse(items, nextCursor, hasMore));
    }
}
