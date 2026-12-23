using System.Security.Claims;

namespace DentalPractice.Application;

public interface IEncounterWorkflowService
{
    Task<EncounterOperationResult> CreateEncounterAsync(ClaimsPrincipal user, CreateEncounterRequest request, string idempotencyKey, string correlationId, CancellationToken cancellationToken);
    Task<EncounterOperationResult> CreateRevisionAsync(ClaimsPrincipal user, Guid encounterId, CreateRevisionRequest request, string idempotencyKey, string correlationId, CancellationToken cancellationToken);
    Task<EncounterOperationResult> CreatePrescriptionAsync(ClaimsPrincipal user, CreatePrescriptionRequest request, string idempotencyKey, string correlationId, CancellationToken cancellationToken);
    Task<EncounterOperationResult> UpdatePrescriptionDraftAsync(ClaimsPrincipal user, Guid prescriptionId, UpdatePrescriptionDraftRequest request, string idempotencyKey, string correlationId, CancellationToken cancellationToken);
    Task<EncounterOperationResult> ReviewPrescriptionAsync(ClaimsPrincipal user, Guid prescriptionId, ReviewPrescriptionRequest request, string idempotencyKey, string correlationId, CancellationToken cancellationToken);
    Task<EncounterOperationResult> RejectPrescriptionAsync(ClaimsPrincipal user, Guid prescriptionId, ReviewPrescriptionRequest request, string idempotencyKey, string correlationId, CancellationToken cancellationToken);
    Task<EncounterOperationResult> ApprovePrescriptionAsync(ClaimsPrincipal user, Guid prescriptionId, ApprovePrescriptionRequest request, string idempotencyKey, string correlationId, CancellationToken cancellationToken);
    Task<EncounterOperationResult> AmendPrescriptionAsync(ClaimsPrincipal user, Guid prescriptionId, AmendPrescriptionRequest request, string idempotencyKey, string correlationId, CancellationToken cancellationToken);
    Task<EncounterOperationResult> ApplyAssistanceFieldsAsync(ClaimsPrincipal user, Guid encounterId, ApplyAssistanceFieldsRequest request, string correlationId, CancellationToken cancellationToken);
    Task<EncounterOperationResult> ListEncountersAsync(ClaimsPrincipal user, int clinicId, Guid patientRegistrationId, CancellationToken cancellationToken);
    Task<EncounterOperationResult> GetEncounterAsync(ClaimsPrincipal user, Guid encounterId, CancellationToken cancellationToken);
}
