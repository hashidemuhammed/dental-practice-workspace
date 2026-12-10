using System.Security.Claims;
using DentalPractice.Domain;

namespace DentalPractice.Application;

public sealed record ActiveMembershipDto(
    Guid MembershipId,
    int ClinicId,
    string ClinicCode,
    string ClinicName,
    string Capability,
    DateTimeOffset ValidFromUtc,
    DateTimeOffset? ValidUntilUtc);

public sealed record ActivePatientGrantDto(
    Guid GrantId,
    int ClinicId,
    string ClinicCode,
    string ClinicName,
    string Status,
    DateTimeOffset GrantedAtUtc);

public sealed record PatientSessionDto(
    Guid PatientIdentityId,
    string NormalizedLogin,
    string FullName,
    IReadOnlyList<ActivePatientGrantDto> ClinicGrants);

public sealed record SessionPrincipalDto(
    Guid Id,
    string Username,
    string DisplayName,
    bool IsActive);

public sealed record ScopeResolutionResult(
    bool IsAuthenticated,
    SessionPrincipalDto? Principal,
    IReadOnlyList<ActiveMembershipDto> Memberships,
    PatientSessionDto? PatientIdentity)
{
    public static ScopeResolutionResult Unauthenticated() =>
        new(false, null, [], null);
}

public sealed record ClinicAuthorizationResult(
    bool IsAuthorized,
    int StatusCode,
    Guid? PrincipalId,
    IReadOnlyList<ActiveMembershipDto> ClinicMemberships,
    ActivePatientGrantDto? PatientGrant)
{
    public static ClinicAuthorizationResult Denied(int statusCode, Guid? principalId = null) =>
        new(false, statusCode, principalId, [], null);
}

public sealed record AuditScopeResult(
    bool IsAuthorized,
    int StatusCode,
    Guid? PrincipalId,
    bool IsPlatformReviewer,
    IReadOnlyList<int> AuthorizedClinicIds)
{
    public static AuditScopeResult Denied(int statusCode, Guid? principalId = null) =>
        new(false, statusCode, principalId, false, []);
}

public interface IScopeAuthorizationService
{
    Task<ScopeResolutionResult> ResolveAsync(ClaimsPrincipal user, CancellationToken cancellationToken);

    Task<ClinicAuthorizationResult> AuthorizeClinicStaffAsync(
        ClaimsPrincipal user,
        int clinicId,
        IReadOnlyCollection<ClinicCapability> allowedCapabilities,
        string action,
        string resourceType,
        string resourceId,
        string correlationId,
        CancellationToken cancellationToken);

    Task<ClinicAuthorizationResult> AuthorizeClinicalAccessAsync(
        ClaimsPrincipal user,
        int clinicId,
        string correlationId,
        CancellationToken cancellationToken);

    Task<ClinicAuthorizationResult> AuthorizePatientClinicGrantAsync(
        ClaimsPrincipal user,
        int clinicId,
        string correlationId,
        CancellationToken cancellationToken);

    Task<AuditScopeResult> AuthorizeAuditReadAsync(
        ClaimsPrincipal user,
        int? requestedClinicId,
        string correlationId,
        CancellationToken cancellationToken);
}
