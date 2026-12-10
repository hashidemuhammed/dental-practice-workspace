using System.Security.Claims;
using DentalPractice.Application;
using DentalPractice.Domain;
using Microsoft.EntityFrameworkCore;

namespace DentalPractice.Infrastructure;

public sealed class SqlScopeAuthorizationService(
    DentalPracticeDbContext dbContext,
    IAuditWriter auditWriter) : IScopeAuthorizationService
{
    public async Task<ScopeResolutionResult> ResolveAsync(ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var principalId = ExtractPrincipalId(user);
        if (principalId is null)
            return ScopeResolutionResult.Unauthenticated();

        var principal = await dbContext.Users
            .AsNoTracking()
            .Where(p => p.Id == principalId.Value && p.IsActive)
            .Select(p => new SessionPrincipalDto(p.Id, p.UserName ?? string.Empty, p.DisplayName, p.IsActive))
            .FirstOrDefaultAsync(cancellationToken);

        if (principal is null)
            return ScopeResolutionResult.Unauthenticated();

        var utcNow = DateTimeOffset.UtcNow;
        var memberships = await GetActiveMembershipsAsync(principalId.Value, utcNow, cancellationToken);
        var patientSession = await GetPatientSessionAsync(principalId.Value, cancellationToken);

        return new ScopeResolutionResult(true, principal, memberships, patientSession);
    }

    public async Task<ClinicAuthorizationResult> AuthorizeClinicStaffAsync(
        ClaimsPrincipal user,
        int clinicId,
        IReadOnlyCollection<ClinicCapability> allowedCapabilities,
        string action,
        string resourceType,
        string resourceId,
        string correlationId,
        CancellationToken cancellationToken)
    {
        var principalId = ExtractPrincipalId(user);
        if (principalId is null)
            return ClinicAuthorizationResult.Denied(401);

        var isActivePrincipal = await dbContext.Users
            .AsNoTracking()
            .AnyAsync(p => p.Id == principalId.Value && p.IsActive, cancellationToken);

        if (!isActivePrincipal)
            return ClinicAuthorizationResult.Denied(401);

        var utcNow = DateTimeOffset.UtcNow;
        var activeMemberships = await GetActiveMembershipsAsync(principalId.Value, utcNow, cancellationToken);

        var matched = activeMemberships
            .Where(m => m.ClinicId == clinicId
                && Enum.TryParse<ClinicCapability>(m.Capability, out var cap)
                && allowedCapabilities.Contains(cap))
            .ToList();

        if (matched.Count == 0)
        {
            await auditWriter.WriteAsync(new AuditEntry(
                clinicId,
                principalId.Value,
                action,
                resourceType,
                resourceId,
                "Denied",
                "Caller lacks active required capability in target clinic",
                correlationId), cancellationToken);

            return ClinicAuthorizationResult.Denied(403, principalId.Value);
        }

        return new ClinicAuthorizationResult(true, 200, principalId.Value, matched, null);
    }

    public Task<ClinicAuthorizationResult> AuthorizeClinicalAccessAsync(
        ClaimsPrincipal user,
        int clinicId,
        string correlationId,
        CancellationToken cancellationToken)
    {
        // ClinicAdmin, Receptionist, PlatformReviewer, and PatientIdentity have zero clinical chart access.
        return AuthorizeClinicStaffAsync(
            user,
            clinicId,
            [ClinicCapability.Dentist],
            "ClinicalScopeCheck",
            "ClinicalChart",
            $"clinic:{clinicId}",
            correlationId,
            cancellationToken);
    }

    public async Task<ClinicAuthorizationResult> AuthorizePatientClinicGrantAsync(
        ClaimsPrincipal user,
        int clinicId,
        string correlationId,
        CancellationToken cancellationToken)
    {
        var principalId = ExtractPrincipalId(user);
        if (principalId is null)
            return ClinicAuthorizationResult.Denied(401);

        var isActivePrincipal = await dbContext.Users
            .AsNoTracking()
            .AnyAsync(p => p.Id == principalId.Value && p.IsActive, cancellationToken);

        if (!isActivePrincipal)
            return ClinicAuthorizationResult.Denied(401);

        var grant = await dbContext.ClinicPatientGrants
            .AsNoTracking()
            .Where(g => g.ClinicId == clinicId
                && g.PatientIdentity!.PrincipalId == principalId.Value
                && g.Status == ClinicPatientGrantStatus.Active
                && g.RevokedAtUtc == null
                && g.Clinic!.IsActive)
            .Select(g => new ActivePatientGrantDto(
                g.Id,
                g.ClinicId,
                g.Clinic!.Code,
                g.Clinic.Name,
                g.Status.ToString(),
                g.GrantedAtUtc))
            .FirstOrDefaultAsync(cancellationToken);

        if (grant is null)
        {
            await auditWriter.WriteAsync(new AuditEntry(
                clinicId,
                principalId.Value,
                "PatientClinicScopeCheck",
                "ClinicPatientGrant",
                $"clinic:{clinicId}",
                "Denied",
                "Caller lacks active clinic patient grant",
                correlationId), cancellationToken);

            return ClinicAuthorizationResult.Denied(403, principalId.Value);
        }

        return new ClinicAuthorizationResult(true, 200, principalId.Value, [], grant);
    }

    public async Task<AuditScopeResult> AuthorizeAuditReadAsync(
        ClaimsPrincipal user,
        int? requestedClinicId,
        string correlationId,
        CancellationToken cancellationToken)
    {
        var principalId = ExtractPrincipalId(user);
        if (principalId is null)
            return AuditScopeResult.Denied(401);

        var isActivePrincipal = await dbContext.Users
            .AsNoTracking()
            .AnyAsync(p => p.Id == principalId.Value && p.IsActive, cancellationToken);

        if (!isActivePrincipal)
            return AuditScopeResult.Denied(401);

        var utcNow = DateTimeOffset.UtcNow;
        var activeMemberships = await GetActiveMembershipsAsync(principalId.Value, utcNow, cancellationToken);

        var isPlatformReviewer = activeMemberships.Any(m =>
            string.Equals(m.Capability, ClinicCapability.PlatformReviewer.ToString(), StringComparison.Ordinal));

        if (isPlatformReviewer)
        {
            return new AuditScopeResult(
                true,
                200,
                principalId.Value,
                true,
                requestedClinicId.HasValue ? [requestedClinicId.Value] : []);
        }

        var adminClinicIds = activeMemberships
            .Where(m => string.Equals(m.Capability, ClinicCapability.ClinicAdmin.ToString(), StringComparison.Ordinal))
            .Select(m => m.ClinicId)
            .Distinct()
            .ToList();

        if (adminClinicIds.Count == 0 || (requestedClinicId.HasValue && !adminClinicIds.Contains(requestedClinicId.Value)))
        {
            await auditWriter.WriteAsync(new AuditEntry(
                requestedClinicId,
                principalId.Value,
                "AuditRead",
                "AuditEvent",
                requestedClinicId?.ToString() ?? "all",
                "Denied",
                "Caller lacks authorized ClinicAdmin or PlatformReviewer scope",
                correlationId), cancellationToken);

            return AuditScopeResult.Denied(403, principalId.Value);
        }

        var authorizedClinics = requestedClinicId.HasValue
            ? new List<int> { requestedClinicId.Value }
            : adminClinicIds;

        return new AuditScopeResult(true, 200, principalId.Value, false, authorizedClinics);
    }

    private async Task<List<ActiveMembershipDto>> GetActiveMembershipsAsync(
        Guid principalId,
        DateTimeOffset utcNow,
        CancellationToken cancellationToken)
    {
        return await dbContext.Memberships
            .AsNoTracking()
            .Where(m => m.PrincipalId == principalId
                && m.RevokedAtUtc == null
                && m.ValidFromUtc <= utcNow
                && (m.ValidUntilUtc == null || m.ValidUntilUtc > utcNow)
                && m.Clinic!.IsActive)
            .OrderBy(m => m.ClinicId)
            .ThenBy(m => m.Capability)
            .Select(m => new ActiveMembershipDto(
                m.Id,
                m.ClinicId,
                m.Clinic!.Code,
                m.Clinic.Name,
                m.Capability.ToString(),
                m.ValidFromUtc,
                m.ValidUntilUtc))
            .ToListAsync(cancellationToken);
    }

    private async Task<PatientSessionDto?> GetPatientSessionAsync(Guid principalId, CancellationToken cancellationToken)
    {
        var patient = await dbContext.PatientIdentities
            .AsNoTracking()
            .Where(p => p.PrincipalId == principalId)
            .Select(p => new { p.Id, p.NormalizedLogin, p.FullName })
            .FirstOrDefaultAsync(cancellationToken);

        if (patient is null)
            return null;

        var grants = await dbContext.ClinicPatientGrants
            .AsNoTracking()
            .Where(g => g.PatientIdentityId == patient.Id
                && g.Status == ClinicPatientGrantStatus.Active
                && g.RevokedAtUtc == null
                && g.Clinic!.IsActive)
            .OrderBy(g => g.ClinicId)
            .Select(g => new ActivePatientGrantDto(
                g.Id,
                g.ClinicId,
                g.Clinic!.Code,
                g.Clinic.Name,
                g.Status.ToString(),
                g.GrantedAtUtc))
            .ToListAsync(cancellationToken);

        return new PatientSessionDto(patient.Id, patient.NormalizedLogin, patient.FullName, grants);
    }

    public static Guid? ExtractPrincipalId(ClaimsPrincipal user)
    {
        if (user.Identity?.IsAuthenticated != true)
            return null;

        var rawSub = user.FindFirst("sub")?.Value
            ?? user.FindFirst(ClaimTypes.NameIdentifier)?.Value;

        return Guid.TryParse(rawSub, out var principalId) ? principalId : null;
    }
}
