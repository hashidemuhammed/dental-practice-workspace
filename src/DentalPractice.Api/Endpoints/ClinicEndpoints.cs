using System.Security.Claims;
using DentalPractice.Application;
using DentalPractice.Domain;
using DentalPractice.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace DentalPractice.Api.Endpoints;

public static class ClinicEndpoints
{
    public static IEndpointRouteBuilder MapClinicEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/clinics")
            .RequireAuthorization();

        group.MapGet("/{id:int}/staff", ListStaffAsync);
        group.MapPatch("/{id:int}/staff/{memberId:guid}", UpdateStaffCapabilityAsync);
        group.MapPut("/{id:int}/settings", UpdateClinicSettingsAsync);
        group.MapGet("/{id:int}/clinical-access", CheckClinicalAccessAsync);
        group.MapGet("/{id:int}/patient-access", CheckPatientAccessAsync);

        return app;
    }

    private static async Task<IResult> ListStaffAsync(
        int id,
        ClaimsPrincipal user,
        IScopeAuthorizationService scopeAuth,
        DentalPracticeDbContext dbContext,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var auth = await scopeAuth.AuthorizeClinicStaffAsync(
            user,
            id,
            [ClinicCapability.ClinicAdmin, ClinicCapability.Receptionist, ClinicCapability.Dentist],
            "ClinicStaffList",
            "Clinic",
            id.ToString(),
            httpContext.TraceIdentifier,
            cancellationToken);

        if (!auth.IsAuthorized)
            return Results.Json(new { error = "forbidden" }, statusCode: auth.StatusCode);

        var profilesByPrincipal = await dbContext.DentistProfiles
            .AsNoTracking()
            .Where(d => d.ClinicId == id)
            .ToDictionaryAsync(
                d => d.PrincipalId,
                d => new DentistProfileDto(
                    d.Id,
                    d.ClinicId,
                    d.PrincipalId,
                    d.LicenseNumber,
                    d.Specialty,
                    d.WorkingHoursJson,
                    d.IsActive),
                cancellationToken);

        var staff = await dbContext.Memberships
            .AsNoTracking()
            .Where(m => m.ClinicId == id)
            .OrderBy(m => m.Principal!.DisplayName)
            .ThenBy(m => m.Capability)
            .Select(m => new
            {
                m.Id,
                m.PrincipalId,
                Username = m.Principal!.UserName ?? string.Empty,
                m.Principal.DisplayName,
                Capability = m.Capability.ToString(),
                m.Principal.IsActive,
                m.ValidFromUtc,
                m.ValidUntilUtc,
                m.RevokedAtUtc
            })
            .ToListAsync(cancellationToken);

        var result = staff.Select(s => new StaffMemberDto(
            s.Id,
            s.PrincipalId,
            s.Username,
            s.DisplayName,
            s.Capability,
            s.IsActive && s.RevokedAtUtc is null,
            s.ValidFromUtc,
            s.ValidUntilUtc,
            s.RevokedAtUtc,
            profilesByPrincipal.GetValueOrDefault(s.PrincipalId))).ToList();

        return Results.Ok(result);
    }

    private static async Task<IResult> UpdateStaffCapabilityAsync(
        int id,
        Guid memberId,
        UpdateStaffCapabilityRequest request,
        ClaimsPrincipal user,
        IScopeAuthorizationService scopeAuth,
        DentalPracticeDbContext dbContext,
        IAuditWriter auditWriter,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var correlationId = httpContext.TraceIdentifier;
        var auth = await scopeAuth.AuthorizeClinicStaffAsync(
            user,
            id,
            [ClinicCapability.ClinicAdmin],
            "StaffCapabilityUpdate",
            "Membership",
            memberId.ToString(),
            correlationId,
            cancellationToken);

        if (!auth.IsAuthorized)
            return Results.Json(new { error = "forbidden" }, statusCode: auth.StatusCode);

        if (!Enum.TryParse<ClinicCapability>(request.Capability, ignoreCase: true, out var capability)
            || (capability != ClinicCapability.Receptionist && capability != ClinicCapability.Dentist))
        {
            return Results.BadRequest(new { error = "unsupported_capability" });
        }

        var normalizedAction = request.Action?.Trim().ToLowerInvariant();
        if (normalizedAction is not ("assign" or "revoke"))
            return Results.BadRequest(new { error = "unsupported_action" });

        var clinicExists = await dbContext.Clinics.AsNoTracking().AnyAsync(c => c.Id == id && c.IsActive, cancellationToken);
        if (!clinicExists)
            return Results.NotFound(new { error = "not_found" });

        var utcNow = DateTimeOffset.UtcNow;

        // First try matching an existing Membership.Id strictly within clinic {id}.
        var membership = await dbContext.Memberships
            .FirstOrDefaultAsync(m => m.Id == memberId && m.ClinicId == id, cancellationToken);

        if (membership is null)
        {
            // Never leak or mutate memberships belonging to another clinic.
            var belongsToOtherClinic = await dbContext.Memberships
                .AsNoTracking()
                .AnyAsync(m => m.Id == memberId && m.ClinicId != id, cancellationToken);

            if (belongsToOtherClinic)
            {
                await auditWriter.WriteAsync(new AuditEntry(
                    id,
                    auth.PrincipalId,
                    "StaffCapabilityUpdate",
                    "Membership",
                    memberId.ToString(),
                    "Denied",
                    "Cross-clinic membership reference rejected",
                    correlationId), cancellationToken);

                return Results.NotFound(new { error = "not_found" });
            }

            var targetPrincipal = await dbContext.Users
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.Id == memberId && p.IsActive, cancellationToken);

            var isPatient = await dbContext.PatientIdentities
                .AsNoTracking()
                .AnyAsync(p => p.PrincipalId == memberId, cancellationToken);

            if (targetPrincipal is null || isPatient)
                return Results.NotFound(new { error = "not_found" });

            membership = await dbContext.Memberships
                .Where(m => m.ClinicId == id && m.PrincipalId == memberId && m.Capability == capability)
                .OrderBy(m => m.RevokedAtUtc != null)
                .ThenByDescending(m => m.ValidFromUtc)
                .FirstOrDefaultAsync(cancellationToken);
        }

        if (normalizedAction == "assign")
        {
            if (membership is null)
            {
                membership = new Membership
                {
                    Id = Guid.NewGuid(),
                    ClinicId = id,
                    PrincipalId = memberId,
                    Capability = capability,
                    ValidFromUtc = utcNow
                };
                dbContext.Memberships.Add(membership);
            }
            else
            {
                if (membership.Capability != capability)
                    return Results.BadRequest(new { error = "capability_mismatch" });

                membership.RevokedAtUtc = null;
                membership.ValidFromUtc = utcNow;
                membership.ValidUntilUtc = null;
            }

            if (capability == ClinicCapability.Dentist)
            {
                await EnsureOrUpdateDentistProfileAsync(dbContext, id, membership.PrincipalId, request, cancellationToken);
            }

            await dbContext.SaveChangesAsync(cancellationToken);

            await auditWriter.WriteAsync(new AuditEntry(
                id,
                auth.PrincipalId,
                "StaffCapabilityAssigned",
                "Membership",
                membership.Id.ToString(),
                "Success",
                $"Assigned capability {capability}",
                correlationId), cancellationToken);
        }
        else
        {
            if (membership is null || membership.RevokedAtUtc is not null)
                return Results.NotFound(new { error = "not_found" });

            if (membership.Capability != capability)
                return Results.BadRequest(new { error = "capability_mismatch" });

            membership.RevokedAtUtc = utcNow;

            if (capability == ClinicCapability.Dentist)
            {
                var profile = await dbContext.DentistProfiles
                    .FirstOrDefaultAsync(d => d.ClinicId == id && d.PrincipalId == membership.PrincipalId, cancellationToken);
                if (profile is not null)
                {
                    profile.IsActive = false;
                    var rules = await dbContext.AvailabilityRules
                        .Where(r => r.ClinicId == id && r.DentistId == profile.Id && r.IsActive)
                        .ToListAsync(cancellationToken);
                    foreach (var rule in rules)
                    {
                        rule.IsActive = false;
                    }
                }
            }

            await dbContext.SaveChangesAsync(cancellationToken);

            await auditWriter.WriteAsync(new AuditEntry(
                id,
                auth.PrincipalId,
                "StaffCapabilityRevoked",
                "Membership",
                membership.Id.ToString(),
                "Success",
                $"Revoked capability {capability}",
                correlationId), cancellationToken);
        }

        var updated = await dbContext.Memberships
            .AsNoTracking()
            .Where(m => m.Id == membership.Id)
            .Select(m => new StaffMemberDto(
                m.Id,
                m.PrincipalId,
                m.Principal!.UserName ?? string.Empty,
                m.Principal.DisplayName,
                m.Capability.ToString(),
                m.Principal.IsActive && m.RevokedAtUtc == null,
                m.ValidFromUtc,
                m.ValidUntilUtc,
                m.RevokedAtUtc,
                null))
            .FirstAsync(cancellationToken);

        return Results.Ok(updated);
    }

    private static async Task EnsureOrUpdateDentistProfileAsync(
        DentalPracticeDbContext dbContext,
        int clinicId,
        Guid principalId,
        UpdateStaffCapabilityRequest request,
        CancellationToken cancellationToken)
    {
        var profile = await dbContext.DentistProfiles
            .FirstOrDefaultAsync(d => d.ClinicId == clinicId && d.PrincipalId == principalId, cancellationToken);

        if (profile is null)
        {
            profile = new DentistProfile
            {
                Id = Guid.NewGuid(),
                ClinicId = clinicId,
                PrincipalId = principalId,
                LicenseNumber = string.IsNullOrWhiteSpace(request.LicenseNumber) ? $"DEN-{clinicId}-{principalId.ToString("N")[..6].ToUpperInvariant()}" : request.LicenseNumber.Trim(),
                Specialty = string.IsNullOrWhiteSpace(request.Specialty) ? "General Dentistry" : request.Specialty.Trim(),
                WorkingHoursJson = string.IsNullOrWhiteSpace(request.WorkingHoursJson) ? "{}" : request.WorkingHoursJson.Trim(),
                IsActive = true
            };
            dbContext.DentistProfiles.Add(profile);
        }
        else
        {
            profile.IsActive = true;
            if (!string.IsNullOrWhiteSpace(request.LicenseNumber))
                profile.LicenseNumber = request.LicenseNumber.Trim();
            if (!string.IsNullOrWhiteSpace(request.Specialty))
                profile.Specialty = request.Specialty.Trim();
            if (!string.IsNullOrWhiteSpace(request.WorkingHoursJson))
                profile.WorkingHoursJson = request.WorkingHoursJson.Trim();
        }

        var clinicTimezone = await dbContext.Clinics
            .AsNoTracking()
            .Where(c => c.Id == clinicId)
            .Select(c => c.Timezone)
            .FirstOrDefaultAsync(cancellationToken) ?? "UTC";

        await UpsertAvailabilityRuleAsync(dbContext, clinicId, profile.Id, clinicTimezone, profile.WorkingHoursJson, cancellationToken);
    }

    private static async Task UpsertAvailabilityRuleAsync(
        DentalPracticeDbContext dbContext,
        int clinicId,
        Guid dentistProfileId,
        string localTimezone,
        string workingHoursJson,
        CancellationToken cancellationToken)
    {
        var rule = await dbContext.AvailabilityRules
            .FirstOrDefaultAsync(r => r.ClinicId == clinicId && r.DentistId == dentistProfileId && r.IsActive, cancellationToken);

        if (rule is null)
        {
            dbContext.AvailabilityRules.Add(new AvailabilityRule
            {
                Id = Guid.NewGuid(),
                ClinicId = clinicId,
                DentistId = dentistProfileId,
                LocalTimezone = localTimezone,
                EffectiveFromUtc = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero),
                EffectiveToUtc = null,
                WorkingHoursJson = workingHoursJson,
                SlotDurationMinutes = 30,
                IsActive = true
            });
            return;
        }

        rule.LocalTimezone = localTimezone;
        rule.WorkingHoursJson = workingHoursJson;
    }

    private static async Task<IResult> UpdateClinicSettingsAsync(
        int id,
        UpdateClinicSettingsRequest request,
        ClaimsPrincipal user,
        IScopeAuthorizationService scopeAuth,
        DentalPracticeDbContext dbContext,
        IAuditWriter auditWriter,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var correlationId = httpContext.TraceIdentifier;
        var auth = await scopeAuth.AuthorizeClinicStaffAsync(
            user,
            id,
            [ClinicCapability.ClinicAdmin],
            "ClinicSettingsUpdate",
            "ClinicSettingsVersion",
            id.ToString(),
            correlationId,
            cancellationToken);

        if (!auth.IsAuthorized || auth.PrincipalId is null)
            return Results.Json(new { error = "forbidden" }, statusCode: auth.StatusCode);

        if (string.IsNullOrWhiteSpace(request.SettingsJson))
            return Results.BadRequest(new { error = "invalid_settings" });

        var clinic = await dbContext.Clinics.FirstOrDefaultAsync(c => c.Id == id && c.IsActive, cancellationToken);
        if (clinic is null)
            return Results.NotFound(new { error = "not_found" });

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        if (!string.IsNullOrWhiteSpace(request.Name))
            clinic.Name = request.Name.Trim();
        if (!string.IsNullOrWhiteSpace(request.Town))
            clinic.Town = request.Town.Trim();
        if (!string.IsNullOrWhiteSpace(request.Timezone))
            clinic.Timezone = request.Timezone.Trim();

        if (request.DentistWorkingHours is { Count: > 0 })
        {
            var clinicDentists = await dbContext.DentistProfiles
                .Where(d => d.ClinicId == id)
                .ToDictionaryAsync(d => d.PrincipalId, cancellationToken);

            foreach (var item in request.DentistWorkingHours)
            {
                if (!clinicDentists.TryGetValue(item.PrincipalId, out var dentistProfile))
                {
                    await transaction.RollbackAsync(cancellationToken);
                    await auditWriter.WriteAsync(new AuditEntry(
                        id,
                        auth.PrincipalId,
                        "ClinicSettingsUpdate",
                        "DentistProfile",
                        item.PrincipalId.ToString(),
                        "Denied",
                        "Target dentist profile does not belong to clinic",
                        correlationId), cancellationToken);

                    return Results.NotFound(new { error = "dentist_not_found_in_clinic" });
                }

                dentistProfile.WorkingHoursJson = string.IsNullOrWhiteSpace(item.WorkingHoursJson)
                    ? "{}"
                    : item.WorkingHoursJson.Trim();

                await UpsertAvailabilityRuleAsync(
                    dbContext,
                    id,
                    dentistProfile.Id,
                    clinic.Timezone,
                    dentistProfile.WorkingHoursJson,
                    cancellationToken);
            }
        }

        var latestVersion = await dbContext.ClinicSettingsVersions
            .Where(s => s.ClinicId == id)
            .Select(s => (int?)s.Version)
            .MaxAsync(cancellationToken) ?? 0;

        var utcNow = DateTimeOffset.UtcNow;
        var nextSettings = new ClinicSettingsVersion
        {
            Id = Guid.NewGuid(),
            ClinicId = id,
            Version = latestVersion + 1,
            SettingsJson = request.SettingsJson.Trim(),
            UpdatedByPrincipalId = auth.PrincipalId.Value,
            CreatedAtUtc = utcNow
        };

        dbContext.ClinicSettingsVersions.Add(nextSettings);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        await auditWriter.WriteAsync(new AuditEntry(
            id,
            auth.PrincipalId,
            "ClinicSettingsUpdated",
            "ClinicSettingsVersion",
            nextSettings.Id.ToString(),
            "Success",
            $"Published settings version {nextSettings.Version}",
            correlationId), cancellationToken);

        var profiles = await dbContext.DentistProfiles
            .AsNoTracking()
            .Where(d => d.ClinicId == id)
            .OrderBy(d => d.LicenseNumber)
            .Select(d => new DentistProfileDto(
                d.Id,
                d.ClinicId,
                d.PrincipalId,
                d.LicenseNumber,
                d.Specialty,
                d.WorkingHoursJson,
                d.IsActive))
            .ToListAsync(cancellationToken);

        return Results.Ok(new ClinicSettingsResponse(
            clinic.Id,
            nextSettings.Version,
            clinic.Name,
            clinic.Town,
            clinic.Timezone,
            nextSettings.SettingsJson,
            nextSettings.CreatedAtUtc,
            profiles));
    }

    private static async Task<IResult> CheckClinicalAccessAsync(
        int id,
        ClaimsPrincipal user,
        IScopeAuthorizationService scopeAuth,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var auth = await scopeAuth.AuthorizeClinicalAccessAsync(
            user,
            id,
            httpContext.TraceIdentifier,
            cancellationToken);

        if (!auth.IsAuthorized)
            return Results.Json(new { error = "forbidden" }, statusCode: auth.StatusCode);

        return Results.Ok(new
        {
            clinicId = id,
            clinicalScope = "authorized",
            chartsReady = false
        });
    }

    private static async Task<IResult> CheckPatientAccessAsync(
        int id,
        ClaimsPrincipal user,
        IScopeAuthorizationService scopeAuth,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var auth = await scopeAuth.AuthorizePatientClinicGrantAsync(
            user,
            id,
            httpContext.TraceIdentifier,
            cancellationToken);

        if (!auth.IsAuthorized || auth.PatientGrant is null)
            return Results.Json(new { error = "forbidden" }, statusCode: auth.StatusCode);

        return Results.Ok(new
        {
            clinicId = id,
            grantId = auth.PatientGrant.GrantId,
            status = auth.PatientGrant.Status
        });
    }
}
