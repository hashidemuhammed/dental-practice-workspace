namespace DentalPractice.Application;

public sealed record RegisterPatientRequest(
    string? Login,
    string? Username,
    string Password,
    string FullName)
{
    public string ResolveLogin() =>
        !string.IsNullOrWhiteSpace(Login) ? Login : (Username ?? string.Empty);
}

public sealed record RegisterPatientResponse(
    Guid PrincipalId,
    Guid PatientIdentityId,
    string Login,
    string FullName,
    string AccountType);

public sealed record LoginRequest(
    string? Login,
    string? Username,
    string Password)
{
    public string ResolveLogin() =>
        !string.IsNullOrWhiteSpace(Login) ? Login : (Username ?? string.Empty);
}

public sealed record LoginResponse(
    string AccessToken,
    string TokenType,
    DateTimeOffset ExpiresAtUtc,
    SessionPrincipalDto Principal,
    IReadOnlyList<ActiveMembershipDto> Memberships,
    PatientSessionDto? PatientIdentity);

public sealed record SessionResponse(
    SessionPrincipalDto Principal,
    IReadOnlyList<ActiveMembershipDto> Memberships,
    PatientSessionDto? PatientIdentity);

public sealed record DentistProfileDto(
    Guid Id,
    int ClinicId,
    Guid PrincipalId,
    string LicenseNumber,
    string Specialty,
    string WorkingHoursJson,
    bool IsActive);

public sealed record StaffMemberDto(
    Guid MembershipId,
    Guid PrincipalId,
    string Username,
    string DisplayName,
    string Capability,
    bool IsActive,
    DateTimeOffset ValidFromUtc,
    DateTimeOffset? ValidUntilUtc,
    DateTimeOffset? RevokedAtUtc,
    DentistProfileDto? DentistProfile);

public sealed record UpdateStaffCapabilityRequest(
    string Capability,
    string Action,
    string? LicenseNumber = null,
    string? Specialty = null,
    string? WorkingHoursJson = null);

public sealed record UpdateDentistWorkingHoursItem(
    Guid PrincipalId,
    string WorkingHoursJson);

public sealed record UpdateClinicSettingsRequest(
    string? Name,
    string? Town,
    string? Timezone,
    string SettingsJson,
    IReadOnlyList<UpdateDentistWorkingHoursItem>? DentistWorkingHours = null);

public sealed record ClinicSettingsResponse(
    int ClinicId,
    int Version,
    string Name,
    string Town,
    string Timezone,
    string SettingsJson,
    DateTimeOffset CreatedAtUtc,
    IReadOnlyList<DentistProfileDto> DentistProfiles);

public sealed record AuditEventDto(
    long Id,
    int? ClinicId,
    Guid? ActorPrincipalId,
    string Action,
    string ResourceType,
    string ResourceId,
    string Outcome,
    string Reason,
    string CorrelationId,
    DateTimeOffset OccurredAtUtc);

public sealed record AuditPageResponse(
    IReadOnlyList<AuditEventDto> Items,
    long? NextCursor,
    bool HasMore);
