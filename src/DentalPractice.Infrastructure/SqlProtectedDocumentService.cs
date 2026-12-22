using System.Security.Claims;
using System.Security.Cryptography;
using DentalPractice.Application;
using DentalPractice.Domain;
using Microsoft.EntityFrameworkCore;

namespace DentalPractice.Infrastructure;

public sealed class SqlProtectedDocumentService(
    DentalPracticeDbContext db,
    IScopeAuthorizationService scopeAuthorization,
    IPrivateDocumentStorage storage) : IProtectedDocumentService
{
    private const string TemplateVersion = "p05-v1";
    private static readonly string[] SupportedLocales = ["en", "en-ml"];

    public async Task<DocumentOperationResult> EnqueueAsync(
        ClaimsPrincipal user,
        Guid prescriptionId,
        RenderApprovedPrescriptionRequest request,
        string correlationId,
        CancellationToken cancellationToken)
    {
        if (!await db.PrescriptionDrafts.AsNoTracking().AnyAsync(x => x.Id == prescriptionId, cancellationToken))
            return Failure(404, "not_found");

        var context = await LoadAssetContextAsync(
            x => x.ApprovalSnapshot!.PrescriptionDraftId == prescriptionId,
            cancellationToken);
        if (context is null)
        {
            await WriteAuditAsync(null, null, user, "RenderRequest", "Denied", correlationId, cancellationToken);
            return Failure(409, "approved_snapshot_unavailable");
        }

        var scope = await scopeAuthorization.ResolveAsync(user, cancellationToken);
        if (!await CanAccessAsync(user, scope, context, correlationId, cancellationToken))
        {
            await WriteAuditAsync(context.Asset.ClinicId, context.Asset.Id, user, "RenderRequest", "Denied", correlationId, cancellationToken);
            return Failure(404, "not_found");
        }

        if (!SupportedLocales.Contains(request.Locale, StringComparer.Ordinal))
        {
            await WriteAuditAsync(context.Asset.ClinicId, context.Asset.Id, user, "RenderRequest", "Denied", correlationId, cancellationToken);
            return Failure(400, "unsupported_locale");
        }

        if (context.Snapshot.HashSchemeVersion != 1
            || string.IsNullOrWhiteSpace(context.Snapshot.ContentSnapshotJson)
            || !DigestMatches(context.Snapshot.ContentSnapshotJson, context.Snapshot.ContentDigest))
        {
            await WriteAuditAsync(context.Asset.ClinicId, context.Asset.Id, user, "RenderRequest", "Denied", correlationId, cancellationToken);
            return Failure(409, "approved_snapshot_integrity_unavailable");
        }

        if (await IsSupersededAsync(context.Snapshot.Id, cancellationToken))
        {
            await WriteAuditAsync(context.Asset.ClinicId, context.Asset.Id, user, "RenderRequest", "Denied", correlationId, cancellationToken);
            return Failure(409, "document_superseded");
        }

        var asset = await db.DocumentAssets.FirstOrDefaultAsync(
            x => x.ApprovalSnapshotId == context.Snapshot.Id
                && x.TemplateVersion == TemplateVersion
                && x.Locale == request.Locale,
            cancellationToken);
        if (asset is null)
        {
            var now = DateTimeOffset.UtcNow;
            asset = new DocumentAsset
            {
                Id = Guid.NewGuid(),
                ClinicId = context.Asset.ClinicId,
                ApprovalSnapshotId = context.Snapshot.Id,
                TemplateVersion = TemplateVersion,
                Locale = request.Locale,
                Status = DocumentAssetStatus.Queued,
                PrivateKey = $"{Guid.NewGuid():N}.pdf",
                CreatedAtUtc = now
            };
            db.DocumentAssets.Add(asset);
            db.DocumentRenderJobs.Add(new DocumentRenderJob
            {
                Id = Guid.NewGuid(),
                DocumentAssetId = asset.Id,
                Status = DocumentRenderJobStatus.Queued,
                CreatedAtUtc = now,
                UpdatedAtUtc = now
            });
            await db.SaveChangesAsync(cancellationToken);
        }

        if (asset.Status == DocumentAssetStatus.Failed)
        {
            var job = await db.DocumentRenderJobs.FirstOrDefaultAsync(x => x.DocumentAssetId == asset.Id, cancellationToken);
            if (job is null)
                return Failure(503, "document_job_unavailable");
            job.Status = DocumentRenderJobStatus.Queued;
            job.AttemptCount = 0;
            job.LastErrorCode = null;
            job.LeaseExpiresAtUtc = null;
            job.UpdatedAtUtc = DateTimeOffset.UtcNow;
            asset.Status = DocumentAssetStatus.Queued;
            await db.SaveChangesAsync(cancellationToken);
        }

        await WriteAuditAsync(asset.ClinicId, asset.Id, user, "RenderRequest", "Allowed", correlationId, cancellationToken);
        var status = await StatusForAsync(asset.Id, cancellationToken);
        return new DocumentOperationResult(status.Status == nameof(DocumentAssetStatus.Ready) ? 200 : 202, null, status);
    }

    public async Task<DocumentOperationResult> GetStatusAsync(
        ClaimsPrincipal user,
        Guid documentId,
        string correlationId,
        CancellationToken cancellationToken)
    {
        var context = await LoadAssetContextAsync(x => x.Id == documentId, cancellationToken);
        if (context is null)
        {
            await WriteAuditAsync(null, documentId, user, "StatusRead", "Denied", correlationId, cancellationToken);
            return Failure(404, "not_found");
        }

        var scope = await scopeAuthorization.ResolveAsync(user, cancellationToken);
        if (!await CanAccessAsync(user, scope, context, correlationId, cancellationToken))
        {
            await WriteAuditAsync(context.Asset.ClinicId, documentId, user, "StatusRead", "Denied", correlationId, cancellationToken);
            return Failure(404, "not_found");
        }

        await WriteAuditAsync(context.Asset.ClinicId, documentId, user, "StatusRead", "Allowed", correlationId, cancellationToken);
        var status = await StatusForAsync(documentId, cancellationToken);
        if (await IsSupersededAsync(context.Snapshot.Id, cancellationToken))
        {
            if (scope.PatientIdentity is not null)
                return Failure(404, "not_found");
            status = status with { Status = nameof(DocumentAssetStatus.Superseded) };
        }
        return new DocumentOperationResult(200, null, status);
    }

    public async Task<DocumentOperationResult> ListPatientDocumentsAsync(
        ClaimsPrincipal user,
        string correlationId,
        CancellationToken cancellationToken)
    {
        var scope = await scopeAuthorization.ResolveAsync(user, cancellationToken);
        if (!scope.IsAuthenticated || scope.PatientIdentity is null)
        {
            await WriteAuditAsync(null, null, user, "PatientDocumentList", "Denied", correlationId, cancellationToken);
            return Failure(scope.IsAuthenticated ? 403 : 401, "forbidden");
        }

        var clinicIds = scope.PatientIdentity.ClinicGrants.Select(x => x.ClinicId).Distinct().ToArray();
        if (clinicIds.Length == 0)
        {
            await WriteAuditAsync(null, null, user, "PatientDocumentList", "Allowed", correlationId, cancellationToken);
            return new DocumentOperationResult(200, null, Array.Empty<PatientDocumentDto>());
        }

        var documents = await db.DocumentAssets.AsNoTracking()
            .Where(x => x.Status == DocumentAssetStatus.Ready
                && clinicIds.Contains(x.ClinicId)
                && x.ApprovalSnapshot!.Encounter!.PatientRegistration!.PatientIdentityId == scope.PatientIdentity.PatientIdentityId
                && !db.AmendmentLinks.Any(link => link.OriginalApprovalSnapshotId == x.ApprovalSnapshotId))
            .OrderByDescending(x => x.ReadyAtUtc)
            .Select(x => new PatientDocumentDto(
                x.Id,
                x.Status.ToString(),
                x.Locale,
                x.TemplateVersion,
                x.CreatedAtUtc,
                x.ReadyAtUtc))
            .ToListAsync(cancellationToken);

        foreach (var clinicId in clinicIds)
        {
            var grant = await scopeAuthorization.AuthorizePatientClinicGrantAsync(user, clinicId, correlationId, cancellationToken);
            if (!grant.IsAuthorized)
            {
                await WriteAuditAsync(clinicId, null, user, "PatientDocumentList", "Denied", correlationId, cancellationToken);
                return Failure(grant.StatusCode, "forbidden");
            }
        }

        await WriteAuditAsync(null, null, user, "PatientDocumentList", "Allowed", correlationId, cancellationToken);
        return new DocumentOperationResult(200, null, documents);
    }

    public async Task<DocumentDownloadResult> DownloadAsync(
        ClaimsPrincipal user,
        Guid documentId,
        string correlationId,
        CancellationToken cancellationToken)
    {
        var context = await LoadAssetContextAsync(x => x.Id == documentId, cancellationToken);
        if (context is null)
        {
            await WriteAuditAsync(null, documentId, user, "Download", "Denied", correlationId, cancellationToken);
            return DownloadFailure(404, "not_found");
        }

        var scope = await scopeAuthorization.ResolveAsync(user, cancellationToken);
        if (!await CanAccessAsync(user, scope, context, correlationId, cancellationToken)
            || context.Asset.Status != DocumentAssetStatus.Ready
            || await IsSupersededAsync(context.Snapshot.Id, cancellationToken))
        {
            await WriteAuditAsync(context.Asset.ClinicId, documentId, user, "Download", "Denied", correlationId, cancellationToken);
            return DownloadFailure(404, "not_found");
        }

        if (string.IsNullOrWhiteSpace(context.Asset.Digest)
            || context.Snapshot.HashSchemeVersion != 1
            || !DigestMatches(context.Snapshot.ContentSnapshotJson, context.Snapshot.ContentDigest))
        {
            await WriteAuditAsync(context.Asset.ClinicId, documentId, user, "Download", "Denied", correlationId, cancellationToken);
            return DownloadFailure(503, "document_integrity_unavailable");
        }

        var stream = await storage.OpenReadAsync(context.Asset.PrivateKey, cancellationToken);
        if (stream is null || !stream.CanSeek)
        {
            stream?.Dispose();
            await WriteAuditAsync(context.Asset.ClinicId, documentId, user, "Download", "Denied", correlationId, cancellationToken);
            return DownloadFailure(503, "document_unavailable");
        }

        var actualDigest = Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, cancellationToken));
        stream.Position = 0;
        if (stream.Length != context.Asset.ByteLength || !FixedEquals(context.Asset.Digest, actualDigest))
        {
            await stream.DisposeAsync();
            await WriteAuditAsync(context.Asset.ClinicId, documentId, user, "Download", "Denied", correlationId, cancellationToken);
            return DownloadFailure(503, "document_integrity_unavailable");
        }

        await WriteAuditAsync(context.Asset.ClinicId, documentId, user, "Download", "Allowed", correlationId, cancellationToken);
        return new DocumentDownloadResult(200, null, stream, $"approved-prescription-{documentId:N}.pdf");
    }

    private async Task<DocumentAssetContext?> LoadAssetContextAsync(
        System.Linq.Expressions.Expression<Func<DocumentAsset, bool>> predicate,
        CancellationToken cancellationToken)
        => await db.DocumentAssets.AsNoTracking()
            .Where(predicate)
            .Select(x => new DocumentAssetContext(x, x.ApprovalSnapshot!, x.ApprovalSnapshot!.Encounter!, x.ApprovalSnapshot.Encounter!.PatientRegistration!))
            .FirstOrDefaultAsync(cancellationToken);

    private async Task<bool> CanAccessAsync(
        ClaimsPrincipal user,
        ScopeResolutionResult scope,
        DocumentAssetContext context,
        string correlationId,
        CancellationToken cancellationToken)
    {
        if (!scope.IsAuthenticated || scope.Principal is null)
            return false;

        if (scope.PatientIdentity is not null
            && context.Registration.PatientIdentityId == scope.PatientIdentity.PatientIdentityId)
        {
            var patientGrant = await scopeAuthorization.AuthorizePatientClinicGrantAsync(
                user,
                context.Asset.ClinicId,
                correlationId,
                cancellationToken);
            return patientGrant.IsAuthorized;
        }

        if (!scope.Memberships.Any(x => x.ClinicId == context.Asset.ClinicId && x.Capability == ClinicCapability.Dentist.ToString()))
            return false;

        return await db.DentistProfiles.AsNoTracking().AnyAsync(x =>
                x.Id == context.Encounter.OwningDentistId
                && x.PrincipalId == scope.Principal.Id
                && x.ClinicId == context.Asset.ClinicId
                && db.ClinicPatientCareGrants.Any(grant =>
                    grant.Id == context.Encounter.CareGrantId
                    && grant.DentistProfileId == x.Id
                    && grant.PatientRegistrationId == context.Registration.Id
                    && grant.Status == CareGrantStatus.Active
                    && grant.RevokedAtUtc == null),
            cancellationToken);
    }

    private async Task<DocumentStatusDto> StatusForAsync(Guid documentId, CancellationToken cancellationToken)
    {
        var asset = await db.DocumentAssets.AsNoTracking().FirstAsync(x => x.Id == documentId, cancellationToken);
        var job = await db.DocumentRenderJobs.AsNoTracking().FirstOrDefaultAsync(x => x.DocumentAssetId == documentId, cancellationToken);
        return new DocumentStatusDto(
            asset.Id,
            asset.Status.ToString(),
            asset.Locale,
            asset.TemplateVersion,
            asset.Digest,
            job?.AttemptCount ?? 0,
            job?.LastErrorCode);
    }

    private Task<bool> IsSupersededAsync(Guid approvalSnapshotId, CancellationToken cancellationToken)
        => db.AmendmentLinks.AsNoTracking().AnyAsync(x => x.OriginalApprovalSnapshotId == approvalSnapshotId, cancellationToken);

    private async Task WriteAuditAsync(int? clinicId, Guid? documentId, ClaimsPrincipal user, string action, string outcome, string correlationId, CancellationToken cancellationToken)
    {
        var principalValue = user.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(principalValue))
            principalValue = user.FindFirstValue("sub");
        var scope = await scopeAuthorization.ResolveAsync(user, cancellationToken);
        var role = scope.PatientIdentity is not null
            ? "PatientIdentity"
            : scope.Memberships.FirstOrDefault(x => !clinicId.HasValue || x.ClinicId == clinicId.Value)?.Capability ?? "Unknown";
        db.AccessAudits.Add(new AccessAudit
        {
            ClinicId = clinicId,
            DocumentAssetId = documentId,
            ActorKey = Guid.TryParse(principalValue, out var principalId) ? $"principal:{principalId}" : "anonymous",
            ActorRole = role,
            Action = action,
            Outcome = outcome,
            CorrelationId = correlationId,
            OccurredAtUtc = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync(cancellationToken);
    }

    private static bool DigestMatches(string? content, string? digest)
    {
        if (string.IsNullOrEmpty(content) || string.IsNullOrEmpty(digest))
            return false;
        var computed = Convert.ToHexStringLower(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(content)));
        return FixedEquals(computed, digest);
    }

    private static bool FixedEquals(string left, string right)
    {
        if (left.Length != right.Length)
            return false;
        return CryptographicOperations.FixedTimeEquals(
            System.Text.Encoding.ASCII.GetBytes(left),
            System.Text.Encoding.ASCII.GetBytes(right));
    }

    private static DocumentOperationResult Failure(int status, string code) => new(status, code, null);
    private static DocumentDownloadResult DownloadFailure(int status, string code) => new(status, code, null, null);

    private sealed record DocumentAssetContext(
        DocumentAsset Asset,
        ApprovalSnapshot Snapshot,
        Encounter Encounter,
        PatientRegistration Registration);
}
