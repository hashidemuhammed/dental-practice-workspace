using System.Security.Claims;

namespace DentalPractice.Application;

public sealed record SchedulingOperationResult(
    int StatusCode,
    string JsonBody,
    AppointmentDto? Appointment = null);

public interface ISchedulingService
{
    Task<IReadOnlyList<PublicClinicProjection>> GetPublicClinicsAsync(
        string? town,
        CancellationToken cancellationToken);

    Task<(int StatusCode, AvailableSlotsResponse? Response, string? ErrorCode)> GetAvailableSlotsAsync(
        int clinicId,
        DateOnly date,
        Guid? dentistId,
        CancellationToken cancellationToken);

    Task<SchedulingOperationResult> BookAppointmentAsync(
        ClaimsPrincipal user,
        BookAppointmentRequest request,
        string idempotencyKey,
        string correlationId,
        CancellationToken cancellationToken);

    Task<SchedulingOperationResult> RescheduleAppointmentAsync(
        ClaimsPrincipal user,
        Guid appointmentId,
        RescheduleAppointmentRequest request,
        string idempotencyKey,
        string correlationId,
        CancellationToken cancellationToken);

    Task<SchedulingOperationResult> CancelAppointmentAsync(
        ClaimsPrincipal user,
        Guid appointmentId,
        CancelAppointmentRequest request,
        string idempotencyKey,
        string correlationId,
        CancellationToken cancellationToken);

    Task<SchedulingOperationResult> CheckInAppointmentAsync(
        ClaimsPrincipal user,
        Guid appointmentId,
        CheckInAppointmentRequest request,
        string idempotencyKey,
        string correlationId,
        CancellationToken cancellationToken);

    Task<(int StatusCode, AppointmentDto? Appointment, string? ErrorCode)> GetAppointmentAsync(
        ClaimsPrincipal user,
        Guid appointmentId,
        string correlationId,
        CancellationToken cancellationToken);

    Task<(int StatusCode, IReadOnlyList<AppointmentDto>? Appointments, string? ErrorCode)> GetMyAppointmentsAsync(
        ClaimsPrincipal user,
        CancellationToken cancellationToken);

    Task<(int StatusCode, ReceptionQueueResponse? Queue, string? ErrorCode)> GetReceptionQueueAsync(
        ClaimsPrincipal user,
        int clinicId,
        DateOnly? date,
        string correlationId,
        CancellationToken cancellationToken);

    Task<(int StatusCode, IReadOnlyList<ClinicPatientSummaryDto>? Patients, string? ErrorCode)> GetClinicPatientsForReceptionAsync(
        ClaimsPrincipal user,
        int clinicId,
        string correlationId,
        CancellationToken cancellationToken);
}
