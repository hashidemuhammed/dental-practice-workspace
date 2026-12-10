namespace DentalPractice.Domain;

public sealed class Membership
{
    public Guid Id { get; set; }
    public int ClinicId { get; set; }
    public Guid PrincipalId { get; set; }
    public ClinicCapability Capability { get; set; }
    public DateTimeOffset ValidFromUtc { get; set; }
    public DateTimeOffset? ValidUntilUtc { get; set; }
    public DateTimeOffset? RevokedAtUtc { get; set; }

    public Clinic? Clinic { get; set; }
    public Principal? Principal { get; set; }

    public bool IsCurrentlyActive(DateTimeOffset utcNow) =>
        RevokedAtUtc is null
        && ValidFromUtc <= utcNow
        && (ValidUntilUtc is null || ValidUntilUtc > utcNow);
}
