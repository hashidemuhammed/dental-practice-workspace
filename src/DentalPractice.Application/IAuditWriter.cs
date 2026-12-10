namespace DentalPractice.Application;

public sealed record AuditEntry(
    int? ClinicId,
    Guid? ActorPrincipalId,
    string Action,
    string ResourceType,
    string ResourceId,
    string Outcome,
    string Reason,
    string CorrelationId);

public interface IAuditWriter
{
    Task WriteAsync(AuditEntry entry, CancellationToken cancellationToken);
}
