namespace DentalPractice.Domain;

public sealed class DentistProfile
{
    public Guid Id { get; set; }
    public int ClinicId { get; set; }
    public Guid PrincipalId { get; set; }
    public string LicenseNumber { get; set; } = string.Empty;
    public string Specialty { get; set; } = string.Empty;
    public string WorkingHoursJson { get; set; } = "{}";
    public bool IsActive { get; set; } = true;

    public Clinic? Clinic { get; set; }
    public Principal? Principal { get; set; }
}

public sealed class ClinicSettingsVersion
{
    public Guid Id { get; set; }
    public int ClinicId { get; set; }
    public int Version { get; set; }
    public string SettingsJson { get; set; } = "{}";
    public Guid UpdatedByPrincipalId { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }

    public Clinic? Clinic { get; set; }
    public Principal? UpdatedByPrincipal { get; set; }
}

public sealed class AuditEvent
{
    public long Id { get; set; }
    public int? ClinicId { get; set; }
    public Guid? ActorPrincipalId { get; set; }
    public string Action { get; set; } = string.Empty;
    public string ResourceType { get; set; } = string.Empty;
    public string ResourceId { get; set; } = string.Empty;
    public string Outcome { get; set; } = string.Empty;
    public string Reason { get; set; } = string.Empty;
    public string CorrelationId { get; set; } = string.Empty;
    public DateTimeOffset OccurredAtUtc { get; set; }
}
