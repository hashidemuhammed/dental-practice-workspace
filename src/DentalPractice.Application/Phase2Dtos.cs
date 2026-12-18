namespace DentalPractice.Application;

public sealed record PublicDentistProjection(
    Guid DentistId,
    string DisplayName,
    string Specialty);

public sealed record PublicClinicProjection(
    int Id,
    string Code,
    string Name,
    string Town,
    string Timezone,
    double Latitude,
    double Longitude,
    IReadOnlyList<PublicDentistProjection> Dentists);

public sealed record AvailableSlotDto(
    Guid DentistId,
    string DentistName,
    string Specialty,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    string LocalStart,
    string LocalEnd,
    string DisplayTime);

public sealed record AvailableSlotsResponse(
    int ClinicId,
    string ClinicCode,
    string ClinicName,
    string LocalTimezone,
    string Date,
    IReadOnlyList<AvailableSlotDto> Slots);

public sealed record BookAppointmentRequest(
    int ClinicId,
    Guid DentistId,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    Guid? PatientIdentityId = null,
    string? ReasonCode = null);

public sealed record RescheduleAppointmentRequest(
    int ExpectedVersion,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    string ReasonCode,
    Guid? DentistId = null);

public sealed record CancelAppointmentRequest(
    int ExpectedVersion,
    string ReasonCode);

public sealed record CheckInAppointmentRequest(
    int ExpectedVersion);

public sealed record AppointmentEventDto(
    long Id,
    string EventType,
    string? FromStatus,
    string ToStatus,
    DateTimeOffset? PriorStartUtc,
    DateTimeOffset? PriorEndUtc,
    int? PriorVersion,
    DateTimeOffset? NewStartUtc,
    DateTimeOffset? NewEndUtc,
    int? NewVersion,
    string? ReasonCode,
    DateTimeOffset OccurredAtUtc);

public sealed record AppointmentDto(
    Guid Id,
    int ClinicId,
    string ClinicCode,
    string ClinicName,
    string LocalTimezone,
    Guid DentistId,
    string DentistName,
    Guid PatientIdentityId,
    string PatientName,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    string LocalStart,
    string LocalEnd,
    string Status,
    int Version,
    string? ReasonCode,
    Guid? RescheduledFromAppointmentId,
    DateTimeOffset? RescheduledFromStartUtc,
    DateTimeOffset? RescheduledFromEndUtc,
    int? RescheduledFromVersion,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc,
    IReadOnlyList<AppointmentEventDto> History);

public sealed record ReceptionQueueItemDto(
    Guid AppointmentId,
    Guid DentistId,
    string DentistName,
    Guid PatientIdentityId,
    string PatientName,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    string LocalStart,
    string LocalEnd,
    string Status,
    int Version,
    string? ReasonCode,
    DateTimeOffset? RescheduledFromStartUtc,
    DateTimeOffset? RescheduledFromEndUtc,
    int? RescheduledFromVersion,
    IReadOnlyList<AppointmentEventDto> History);

public sealed record ReceptionQueueResponse(
    int ClinicId,
    string ClinicCode,
    string ClinicName,
    string LocalTimezone,
    string Date,
    IReadOnlyList<ReceptionQueueItemDto> Items);

public sealed record ClinicPatientSummaryDto(
    Guid PatientIdentityId,
    string FullName,
    string NormalizedLogin,
    string GrantStatus);
