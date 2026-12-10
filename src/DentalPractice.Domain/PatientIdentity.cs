namespace DentalPractice.Domain;

public sealed class PatientIdentity
{
    public Guid Id { get; set; }
    public Guid PrincipalId { get; set; }
    public string NormalizedLogin { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public DateTimeOffset CreatedAtUtc { get; set; }

    public Principal? Principal { get; set; }
}

public sealed class ClinicPatientGrant
{
    public Guid Id { get; set; }
    public int ClinicId { get; set; }
    public Guid PatientIdentityId { get; set; }
    public ClinicPatientGrantStatus Status { get; set; } = ClinicPatientGrantStatus.Active;
    public DateTimeOffset GrantedAtUtc { get; set; }
    public DateTimeOffset? RevokedAtUtc { get; set; }

    public Clinic? Clinic { get; set; }
    public PatientIdentity? PatientIdentity { get; set; }

    public bool IsCurrentlyActive() =>
        Status == ClinicPatientGrantStatus.Active && RevokedAtUtc is null;
}
