using System.Security.Claims;
using DentalPractice.Application;
using DentalPractice.Domain;
using DentalPractice.Infrastructure;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace DentalPractice.Api.Endpoints;

public static class AuthEndpoints
{
    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var authGroup = app.MapGroup("/api/v1/auth")
            .AllowAnonymous()
            .RequireRateLimiting("AuthRateLimit");

        authGroup.MapPost("/patients/register", RegisterPatientAsync);
        authGroup.MapPost("/login", LoginAsync);

        app.MapGet("/api/v1/session", GetSessionAsync)
            .RequireAuthorization();

        return app;
    }

    private static async Task<IResult> RegisterPatientAsync(
        RegisterPatientRequest request,
        UserManager<Principal> userManager,
        DentalPracticeDbContext dbContext,
        IAuditWriter auditWriter,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var login = request.ResolveLogin().Trim();
        var fullName = request.FullName?.Trim() ?? string.Empty;
        var correlationId = httpContext.TraceIdentifier;

        if (string.IsNullOrWhiteSpace(login) || string.IsNullOrWhiteSpace(request.Password) || string.IsNullOrWhiteSpace(fullName))
        {
            return Results.BadRequest(new { error = "invalid_registration_request" });
        }

        var normalizedLogin = login.ToUpperInvariant();

        var existingPatient = await dbContext.PatientIdentities
            .AsNoTracking()
            .AnyAsync(p => p.NormalizedLogin == normalizedLogin, cancellationToken);

        var existingPrincipal = await userManager.FindByNameAsync(login) is not null;

        if (existingPatient || existingPrincipal)
        {
            await auditWriter.WriteAsync(new AuditEntry(
                null,
                null,
                "PatientRegistrationRejected",
                "PatientIdentity",
                "duplicate-login",
                "Failed",
                "Normalized login already exists",
                correlationId), cancellationToken);

            return Results.Conflict(new { error = "registration_rejected" });
        }

        var utcNow = DateTimeOffset.UtcNow;
        var principal = new Principal
        {
            Id = Guid.NewGuid(),
            UserName = login,
            DisplayName = fullName,
            IsActive = true,
            CreatedAtUtc = utcNow
        };

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var createResult = await userManager.CreateAsync(principal, request.Password);
        if (!createResult.Succeeded)
        {
            await transaction.RollbackAsync(cancellationToken);

            await auditWriter.WriteAsync(new AuditEntry(
                null,
                null,
                "PatientRegistrationRejected",
                "PatientIdentity",
                "validation-failed",
                "Failed",
                "Principal creation failed password or login validation",
                correlationId), cancellationToken);

            return Results.BadRequest(new { error = "registration_rejected" });
        }

        // Patient self-registration strictly creates a PatientIdentity only, with zero staff memberships or clinic grants.
        var patientIdentity = new PatientIdentity
        {
            Id = Guid.NewGuid(),
            PrincipalId = principal.Id,
            NormalizedLogin = normalizedLogin,
            FullName = fullName,
            CreatedAtUtc = utcNow
        };

        dbContext.PatientIdentities.Add(patientIdentity);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        await auditWriter.WriteAsync(new AuditEntry(
            null,
            principal.Id,
            "PatientRegistered",
            "PatientIdentity",
            patientIdentity.Id.ToString(),
            "Success",
            "Patient self-registration completed with patient-only scope",
            correlationId), cancellationToken);

        return Results.Created(
            "/api/v1/session",
            new RegisterPatientResponse(principal.Id, patientIdentity.Id, login, fullName, nameof(PatientIdentity)));
    }

    private static async Task<IResult> LoginAsync(
        LoginRequest request,
        UserManager<Principal> userManager,
        SignInManager<Principal> signInManager,
        ITokenService tokenService,
        IScopeAuthorizationService scopeAuth,
        IAuditWriter auditWriter,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var login = request.ResolveLogin().Trim();
        var correlationId = httpContext.TraceIdentifier;

        if (string.IsNullOrWhiteSpace(login) || string.IsNullOrWhiteSpace(request.Password))
        {
            return Results.Json(new { error = "invalid_credentials" }, statusCode: StatusCodes.Status401Unauthorized);
        }

        var principal = await userManager.FindByNameAsync(login);
        if (principal is null || !principal.IsActive)
        {
            await auditWriter.WriteAsync(new AuditEntry(
                null,
                principal?.Id,
                "LoginFailed",
                "Principal",
                principal?.Id.ToString() ?? "anonymous",
                "Failed",
                "Invalid credentials or inactive principal",
                correlationId), cancellationToken);

            return Results.Json(new { error = "invalid_credentials" }, statusCode: StatusCodes.Status401Unauthorized);
        }

        var signInResult = await signInManager.CheckPasswordSignInAsync(principal, request.Password, lockoutOnFailure: true);
        if (!signInResult.Succeeded)
        {
            await auditWriter.WriteAsync(new AuditEntry(
                null,
                principal.Id,
                "LoginFailed",
                "Principal",
                principal.Id.ToString(),
                "Failed",
                signInResult.IsLockedOut ? "Principal locked out" : "Invalid credentials",
                correlationId), cancellationToken);

            return Results.Json(new { error = "invalid_credentials" }, statusCode: StatusCodes.Status401Unauthorized);
        }

        var token = tokenService.IssueToken(principal);
        var syntheticUser = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim("sub", principal.Id.ToString())],
            "Bearer"));

        var scope = await scopeAuth.ResolveAsync(syntheticUser, cancellationToken);
        if (!scope.IsAuthenticated || scope.Principal is null)
        {
            return Results.Json(new { error = "invalid_credentials" }, statusCode: StatusCodes.Status401Unauthorized);
        }

        await auditWriter.WriteAsync(new AuditEntry(
            null,
            principal.Id,
            "LoginSucceeded",
            "Principal",
            principal.Id.ToString(),
            "Success",
            "Authenticated via password verification",
            correlationId), cancellationToken);

        return Results.Ok(new LoginResponse(
            token.AccessToken,
            "Bearer",
            token.ExpiresAtUtc,
            scope.Principal,
            scope.Memberships,
            scope.PatientIdentity));
    }

    private static async Task<IResult> GetSessionAsync(
        ClaimsPrincipal user,
        IScopeAuthorizationService scopeAuth,
        CancellationToken cancellationToken)
    {
        var scope = await scopeAuth.ResolveAsync(user, cancellationToken);
        if (!scope.IsAuthenticated || scope.Principal is null)
        {
            return Results.Json(new { error = "unauthorized" }, statusCode: StatusCodes.Status401Unauthorized);
        }

        return Results.Ok(new SessionResponse(scope.Principal, scope.Memberships, scope.PatientIdentity));
    }
}
