namespace DentalPractice.Domain;

public sealed class AvailabilityRule
{
    public Guid Id { get; set; }
    public int ClinicId { get; set; }
    public Guid DentistId { get; set; }
    public string LocalTimezone { get; set; } = "UTC";
    public DateTimeOffset EffectiveFromUtc { get; set; }
    public DateTimeOffset? EffectiveToUtc { get; set; }
    public string WorkingHoursJson { get; set; } = "{}";
    public int SlotDurationMinutes { get; set; } = 30;
    public bool IsActive { get; set; } = true;

    public Clinic? Clinic { get; set; }
    public DentistProfile? Dentist { get; set; }
}

public sealed class Appointment
{
    public Guid Id { get; set; }
    public int ClinicId { get; set; }
    public Guid DentistId { get; set; }
    public Guid PatientIdentityId { get; set; }
    public DateTimeOffset StartUtc { get; set; }
    public DateTimeOffset EndUtc { get; set; }
    public AppointmentStatus Status { get; set; } = AppointmentStatus.Booked;
    public int Version { get; set; } = 1;
    public string? ReasonCode { get; set; }
    public Guid? RescheduledFromAppointmentId { get; set; }
    public DateTimeOffset? RescheduledFromStartUtc { get; set; }
    public DateTimeOffset? RescheduledFromEndUtc { get; set; }
    public int? RescheduledFromVersion { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }

    public Clinic? Clinic { get; set; }
    public DentistProfile? Dentist { get; set; }
    public PatientIdentity? PatientIdentity { get; set; }
}

public sealed class SlotClaim
{
    public Guid Id { get; set; }
    public int ClinicId { get; set; }
    public Guid DentistId { get; set; }
    public DateTimeOffset StartUtc { get; set; }
    public DateTimeOffset EndUtc { get; set; }
    public Guid AppointmentId { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset ClaimedAtUtc { get; set; }

    public Clinic? Clinic { get; set; }
    public DentistProfile? Dentist { get; set; }
    public Appointment? Appointment { get; set; }
}

public sealed class AppointmentEvent
{
    public long Id { get; set; }
    public Guid AppointmentId { get; set; }
    public int ClinicId { get; set; }
    public string EventType { get; set; } = string.Empty;
    public string? FromStatus { get; set; }
    public string ToStatus { get; set; } = string.Empty;
    public DateTimeOffset? PriorStartUtc { get; set; }
    public DateTimeOffset? PriorEndUtc { get; set; }
    public int? PriorVersion { get; set; }
    public DateTimeOffset? NewStartUtc { get; set; }
    public DateTimeOffset? NewEndUtc { get; set; }
    public int? NewVersion { get; set; }
    public string? ReasonCode { get; set; }
    public Guid? ActorPrincipalId { get; set; }
    public DateTimeOffset OccurredAtUtc { get; set; }

    public Appointment? Appointment { get; set; }
    public Clinic? Clinic { get; set; }
}

public sealed class IdempotencyRecord
{
    public Guid Id { get; set; }
    public string ActorKey { get; set; } = string.Empty;
    public string Operation { get; set; } = string.Empty;
    public string IdempotencyKey { get; set; } = string.Empty;
    public string? RequestHash { get; set; }
    public string ResourceId { get; set; } = string.Empty;
    public int ResponseStatusCode { get; set; }
    public string ResponseBodyJson { get; set; } = "{}";
    public DateTimeOffset CreatedAtUtc { get; set; }
}
