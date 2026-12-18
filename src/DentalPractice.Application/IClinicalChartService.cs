using System.Security.Claims;

namespace DentalPractice.Application;

public interface IClinicalChartService
{
    Task<ClinicalOperationResult> CreateCareGrantAsync(
        ClaimsPrincipal user,
        int clinicId,
        CreateCareGrantRequest request,
        string correlationId,
        CancellationToken cancellationToken);

    Task<ClinicalOperationResult> RevokeCareGrantAsync(
        ClaimsPrincipal user,
        int clinicId,
        Guid grantId,
        string correlationId,
        CancellationToken cancellationToken);

    Task<ClinicalOperationResult> ListCareGrantsAsync(
        ClaimsPrincipal user,
        int clinicId,
        string correlationId,
        CancellationToken cancellationToken);

    Task<ClinicalOperationResult> RegisterClinicPatientAsync(
        ClaimsPrincipal user,
        RegisterClinicPatientRequest request,
        string? purpose,
        string correlationId,
        CancellationToken cancellationToken);

    Task<ClinicalOperationResult> ListClinicPatientsAsync(
        ClaimsPrincipal user,
        int clinicId,
        string correlationId,
        CancellationToken cancellationToken);

    Task<ClinicalOperationResult> GetPatientDemographicsAsync(
        ClaimsPrincipal user,
        Guid patientRegistrationId,
        string? purpose,
        string correlationId,
        CancellationToken cancellationToken);

    Task<ClinicalOperationResult> GetPatientChartAsync(
        ClaimsPrincipal user,
        Guid patientRegistrationId,
        string? purpose,
        string correlationId,
        CancellationToken cancellationToken);

    Task<ClinicalOperationResult> GetPatientChartHistoryAsync(
        ClaimsPrincipal user,
        Guid patientRegistrationId,
        string? purpose,
        string correlationId,
        CancellationToken cancellationToken);

    Task<ClinicalOperationResult> SubmitPatientHistoryReportAsync(
        ClaimsPrincipal user,
        SubmitPatientHistoryReportRequest request,
        string? purpose,
        string correlationId,
        CancellationToken cancellationToken);

    Task<ClinicalOperationResult> ListMyPatientRegistrationsAsync(
        ClaimsPrincipal user,
        CancellationToken cancellationToken);

    Task<ClinicalOperationResult> VerifyOrAmendChartAsync(
        ClaimsPrincipal user,
        Guid patientRegistrationId,
        ChartVerifyRequest request,
        string? purpose,
        string correlationId,
        CancellationToken cancellationToken);
}
