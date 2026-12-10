using System.Text.RegularExpressions;
using DentalPractice.Application;
using DentalPractice.Domain;

namespace DentalPractice.Infrastructure;

public sealed partial class SqlAuditWriter(DentalPracticeDbContext dbContext) : IAuditWriter
{
    public async Task WriteAsync(AuditEntry entry, CancellationToken cancellationToken)
    {
        var auditEvent = new AuditEvent
        {
            ClinicId = entry.ClinicId,
            ActorPrincipalId = entry.ActorPrincipalId,
            Action = Sanitize(entry.Action, 100),
            ResourceType = Sanitize(entry.ResourceType, 100),
            ResourceId = Sanitize(entry.ResourceId, 128),
            Outcome = Sanitize(entry.Outcome, 32),
            Reason = Sanitize(entry.Reason, 500),
            CorrelationId = Sanitize(entry.CorrelationId, 128),
            OccurredAtUtc = DateTimeOffset.UtcNow
        };

        dbContext.AuditEvents.Add(auditEvent);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private static string Sanitize(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
            return string.Empty;

        var redacted = SensitivePairRegex().Replace(value.Trim(), "$1=[REDACTED]");
        return redacted.Length <= maxLength ? redacted : redacted[..maxLength];
    }

    [GeneratedRegex(@"(?i)(password|passwd|pwd|token|secret|authorization|bearer)\s*[:=]\s*\S+")]
    private static partial Regex SensitivePairRegex();
}
