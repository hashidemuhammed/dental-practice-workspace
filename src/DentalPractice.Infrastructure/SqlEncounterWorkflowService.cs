using System.Data;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Unicode;
using System.Text.Json;
using DentalPractice.Application;
using DentalPractice.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace DentalPractice.Infrastructure;

public sealed class SqlEncounterWorkflowService(DentalPracticeDbContext db, IScopeAuthorizationService scopeAuth) : IEncounterWorkflowService
{
    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);
    private static readonly JsonSerializerOptions SnapshotJson = new(JsonSerializerDefaults.Web)
    {
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.BasicLatin, UnicodeRanges.Malayalam)
    };
    private const int ApprovalContentSchemaVersion = 1;
    private const string DocumentTemplateVersion = "p05-v1";
    private const string DocumentLocale = "en-ml";

    public Task<EncounterOperationResult> CreateEncounterAsync(ClaimsPrincipal user, CreateEncounterRequest r, string key, string correlationId, CancellationToken ct)
        => MutateAsync(user, r.ClinicId, r.PatientRegistrationId, key, "CreateEncounter", r, ct, async actor =>
        {
            var now = DateTimeOffset.UtcNow;
            var encounter = new Encounter { Id = Guid.NewGuid(), ClinicId = r.ClinicId, PatientRegistrationId = r.PatientRegistrationId, OwningDentistId = actor.Dentist.Id, CareGrantId = actor.CareGrant.Id, Status = EncounterWorkflowStatus.Draft, Version = 1, CreatedAtUtc = now, UpdatedAtUtc = now };
            db.Encounters.Add(encounter);
            var revision = new EncounterRevision { Id = Guid.NewGuid(), EncounterId = encounter.Id, RevisionNumber = 1, SourceState = EncounterWorkflowStatus.Draft, Findings = r.Findings?.Trim() ?? "", PatientInstructions = r.PatientInstructions?.Trim() ?? "", AuthorDentistId = actor.Dentist.Id, ExpectedVersion = 1, CreatedAtUtc = now };
            db.EncounterRevisions.Add(revision);
            await db.SaveChangesAsync(ct);
            revision.ContentHash = await HashAsync(encounter, revision, null, ct);
            await db.SaveChangesAsync(ct);
            await AuditAsync(encounter.ClinicId, actor.PrincipalId, "EncounterCreated", "Encounter", encounter.Id.ToString(), "Success", "EncounterCreated;v=1", correlationId, ct);
            return (new EncounterOperationResult(201, null, await PayloadAsync(encounter.Id, ct)), encounter.Id.ToString());
        });

    public async Task<EncounterOperationResult> CreateRevisionAsync(ClaimsPrincipal user, Guid encounterId, CreateRevisionRequest r, string key, string correlationId, CancellationToken ct)
    {
        var encounter = await db.Encounters.AsNoTracking().FirstOrDefaultAsync(x => x.Id == encounterId, ct);
        if (encounter is null) return Error(404, "not_found");
        var actor = await DentistAsync(user, encounter.ClinicId, encounter.PatientRegistrationId, ct);
        if (actor.Error is not null) return actor.Error;
        if (actor.Dentist.Id != encounter.OwningDentistId) return Error(403, "forbidden");
        if (string.IsNullOrWhiteSpace(key)) return Error(400, "missing_idempotency_key");
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        await LockAsync(tx, $"encounter:{encounterId}", ct);
        var replay = await ReplayAsync(actor.PrincipalId, "CreateEncounterRevision", key, HashRequest(r, encounterId), ct);
        if (replay is not null) { await tx.RollbackAsync(ct); return replay; }
        var currentActor = await DentistAsync(user, encounter.ClinicId, encounter.PatientRegistrationId, ct);
        if (currentActor.Error is not null) return await ConflictAsync(tx, "authorization_revoked", 403);
        var live = await db.Encounters.FirstAsync(x => x.Id == encounterId, ct);
        if (live.Status == EncounterWorkflowStatus.Approved) return await ConflictAsync(tx, "approved_encounter_requires_amend");
        if (live.Version != r.ExpectedVersion) return await ConflictAsync(tx, "encounter_version_stale");
        var latest = await db.EncounterRevisions.Where(x => x.EncounterId == encounterId).OrderByDescending(x => x.RevisionNumber).FirstAsync(ct);
        var now = DateTimeOffset.UtcNow;
        live.Version++; live.Status = EncounterWorkflowStatus.Draft; live.UpdatedAtUtc = now;
        var revision = new EncounterRevision { Id = Guid.NewGuid(), EncounterId = live.Id, RevisionNumber = latest.RevisionNumber + 1, SourceState = EncounterWorkflowStatus.Draft, Findings = r.Findings?.Trim() ?? "", PatientInstructions = r.PatientInstructions?.Trim() ?? "", CorrectionReason = r.CorrectionReason?.Trim(), AuthorDentistId = actor.Dentist.Id, ExpectedVersion = live.Version, CreatedAtUtc = now, SupersedesRevisionId = latest.Id };
        db.EncounterRevisions.Add(revision); await db.SaveChangesAsync(ct);
        revision.ContentHash = await HashAsync(live, revision, null, ct);
        await db.SaveChangesAsync(ct);
        await AuditAsync(live.ClinicId, actor.PrincipalId, "EncounterRevisionCreated", "EncounterRevision", revision.Id.ToString(), "Success", $"EncounterRevisionCreated;v={live.Version}", correlationId, ct);
        await SaveIdempotencyAsync(actor.PrincipalId, "CreateEncounterRevision", key, HashRequest(r, encounterId), revision.Id.ToString(), 201, SerializePayload(await PayloadAsync(live.Id, ct)), ct);
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return new EncounterOperationResult(201, null, await PayloadAsync(live.Id, ct));
    }

    public async Task<EncounterOperationResult> CreatePrescriptionAsync(ClaimsPrincipal user, CreatePrescriptionRequest r, string key, string correlationId, CancellationToken ct)
    {
        var encounter = await db.Encounters.AsNoTracking().FirstOrDefaultAsync(x => x.Id == r.EncounterId, ct);
        if (encounter is null) return Error(404, "not_found");
        var actor = await DentistAsync(user, encounter.ClinicId, encounter.PatientRegistrationId, ct);
        if (actor.Error is not null) return actor.Error;
        if (actor.Dentist.Id != encounter.OwningDentistId) return Error(403, "forbidden");
        var revisionExists = await db.EncounterRevisions.AsNoTracking().AnyAsync(x => x.Id == r.RevisionId && x.EncounterId == encounter.Id, ct);
        if (!revisionExists) return Error(404, "not_found");
        if (string.IsNullOrWhiteSpace(key)) return Error(400, "missing_idempotency_key");

        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        await LockAsync(tx, $"encounter:{encounter.Id}", ct);
        var replay = await ReplayAsync(actor.PrincipalId, "CreatePrescription", key, HashRequest(r), ct);
        if (replay is not null) { await tx.RollbackAsync(ct); return replay; }
        var currentActor = await DentistAsync(user, encounter.ClinicId, encounter.PatientRegistrationId, ct);
        if (currentActor.Error is not null) return await ConflictAsync(tx, "authorization_revoked", 403);
        var liveEncounter = await db.Encounters.FirstAsync(x => x.Id == encounter.Id, ct);
        if (liveEncounter.Status == EncounterWorkflowStatus.Approved) return await ConflictAsync(tx, "approved_encounter_requires_amend");
        var revision = await db.EncounterRevisions.FirstAsync(x => x.Id == r.RevisionId, ct);
        var latestRevisionId = await db.EncounterRevisions.Where(x => x.EncounterId == encounter.Id).OrderByDescending(x => x.RevisionNumber).Select(x => x.Id).FirstAsync(ct);
        if (revision.Id != latestRevisionId || revision.SourceState != EncounterWorkflowStatus.Draft || revision.ExpectedVersion != liveEncounter.Version
            || await db.ApprovalSnapshots.AnyAsync(x => x.RevisionId == revision.Id, ct))
            return await ConflictAsync(tx, "approved_revision_requires_amend");
        var prescription = new PrescriptionDraft { Id = Guid.NewGuid(), EncounterId = encounter.Id, RevisionId = revision.Id, Status = EncounterWorkflowStatus.Draft, AuthorDentistId = actor.Dentist.Id, ClinicianNotes = r.ClinicianNotes?.Trim() ?? "", Version = 1, UpdatedAtUtc = DateTimeOffset.UtcNow };
        liveEncounter.Version++;
        liveEncounter.UpdatedAtUtc = DateTimeOffset.UtcNow;
        db.PrescriptionDrafts.Add(prescription); await db.SaveChangesAsync(ct);
        await ReplaceLinesAsync(prescription.Id, r.Lines, ct);
        await RefreshFlagsAsync(prescription, revision, ct);
        prescription.ContentHash = await HashAsync(liveEncounter, revision, prescription, ct);
        revision.ContentHash = prescription.ContentHash;
        await db.SaveChangesAsync(ct);
        await AuditAsync(encounter.ClinicId, actor.PrincipalId, "PrescriptionDraftCreated", "PrescriptionDraft", prescription.Id.ToString(), "Success", "PrescriptionDraftCreated;v=1", correlationId, ct);
        await SaveIdempotencyAsync(actor.PrincipalId, "CreatePrescription", key, HashRequest(r), prescription.Id.ToString(), 201, SerializePayload(await PayloadAsync(encounter.Id, ct)), ct);
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return new EncounterOperationResult(201, null, await PayloadAsync(encounter.Id, ct));
    }

    public async Task<EncounterOperationResult> UpdatePrescriptionDraftAsync(ClaimsPrincipal user, Guid prescriptionId, UpdatePrescriptionDraftRequest r, string key, string correlationId, CancellationToken ct)
    {
        var prescription = await db.PrescriptionDrafts.AsNoTracking().FirstOrDefaultAsync(x => x.Id == prescriptionId, ct);
        if (prescription is null) return Error(404, "not_found");
        var encounter = await db.Encounters.AsNoTracking().FirstAsync(x => x.Id == prescription.EncounterId, ct);
        var actor = await DentistAsync(user, encounter.ClinicId, encounter.PatientRegistrationId, ct);
        if (actor.Error is not null) return actor.Error;
        if (actor.Dentist.Id != encounter.OwningDentistId) return Error(403, "forbidden");
        if (string.IsNullOrWhiteSpace(key)) return Error(400, "missing_idempotency_key");

        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct); await LockAsync(tx, $"encounter:{encounter.Id}", ct);
        var replay = await ReplayAsync(actor.PrincipalId, "UpdatePrescriptionDraft", key, HashRequest(r, prescriptionId), ct);
        if (replay is not null) { await tx.RollbackAsync(ct); return replay; }
        var currentActor = await DentistAsync(user, encounter.ClinicId, encounter.PatientRegistrationId, ct);
        if (currentActor.Error is not null) return await ConflictAsync(tx, "authorization_revoked", 403);
        var live = await db.PrescriptionDrafts.FirstAsync(x => x.Id == prescriptionId, ct);
        var liveEncounter = await db.Encounters.FirstAsync(x => x.Id == live.EncounterId, ct);
        var revision = await db.EncounterRevisions.FirstAsync(x => x.Id == live.RevisionId, ct);
        if (live.Version != r.ExpectedVersion) return await ConflictAsync(tx, "prescription_version_stale");
        if (live.Status == EncounterWorkflowStatus.Approved) return await ConflictAsync(tx, "approved_prescription_requires_amend");
        if (await db.ApprovalSnapshots.AnyAsync(x => x.RevisionId == revision.Id, ct))
            return await ConflictAsync(tx, "approved_revision_requires_amend");
        live.ClinicianNotes = r.ClinicianNotes?.Trim() ?? ""; live.Status = EncounterWorkflowStatus.Draft; live.Version++; live.UpdatedAtUtc = DateTimeOffset.UtcNow;
        liveEncounter.Status = EncounterWorkflowStatus.Draft; liveEncounter.Version++; liveEncounter.UpdatedAtUtc = live.UpdatedAtUtc;
        revision.SourceState = EncounterWorkflowStatus.Draft;
        await ReplaceLinesAsync(live.Id, r.Lines, ct); await db.SaveChangesAsync(ct);
        await RefreshFlagsAsync(live, revision, ct);
        live.ContentHash = await HashAsync(liveEncounter, revision, live, ct);
        revision.ContentHash = live.ContentHash;
        await db.SaveChangesAsync(ct);
        await AuditAsync(liveEncounter.ClinicId, actor.PrincipalId, "PrescriptionDraftEdited", "PrescriptionDraft", live.Id.ToString(), "Success", $"PrescriptionDraftEdited;v={live.Version};status=Draft", correlationId, ct);
        await SaveIdempotencyAsync(actor.PrincipalId, "UpdatePrescriptionDraft", key, HashRequest(r, prescriptionId), live.Id.ToString(), 200, SerializePayload(await PayloadAsync(live.EncounterId, ct)), ct);
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return new EncounterOperationResult(200, null, await PayloadAsync(live.EncounterId, ct));
    }

    public async Task<EncounterOperationResult> ApprovePrescriptionAsync(ClaimsPrincipal user, Guid prescriptionId, ApprovePrescriptionRequest r, string key, string correlationId, CancellationToken ct)
    {
        var prescription = await db.PrescriptionDrafts.AsNoTracking().FirstOrDefaultAsync(x => x.Id == prescriptionId, ct);
        if (prescription is null) return Error(404, "not_found");
        var encounter = await db.Encounters.AsNoTracking().FirstAsync(x => x.Id == prescription.EncounterId, ct);
        var actor = await DentistAsync(user, encounter.ClinicId, encounter.PatientRegistrationId, ct);
        if (actor.Error is not null) return actor.Error;
        if (actor.Dentist.Id != encounter.OwningDentistId) return Error(403, "forbidden");
        if (string.IsNullOrWhiteSpace(key)) return Error(400, "missing_idempotency_key");

        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct); await LockAsync(tx, $"encounter:{encounter.Id}", ct);
        var replay = await ReplayAsync(actor.PrincipalId, "ApprovePrescription", key, HashRequest(r, prescriptionId), ct);
        if (replay is not null) { await tx.RollbackAsync(ct); return replay; }
        var currentActor = await DentistAsync(user, encounter.ClinicId, encounter.PatientRegistrationId, ct);
        if (currentActor.Error is not null) return await ConflictAsync(tx, "authorization_revoked", 403);
        var live = await db.PrescriptionDrafts.FirstAsync(x => x.Id == prescriptionId, ct);
        var liveEncounter = await db.Encounters.FirstAsync(x => x.Id == live.EncounterId, ct);
        var revision = await db.EncounterRevisions.FirstAsync(x => x.Id == live.RevisionId, ct);
        if (live.Version != r.ExpectedVersion) return await ConflictAsync(tx, "prescription_version_stale");
        await RefreshFlagsAsync(live, revision, ct);
        if (await db.PrescriptionValidationFlags.AnyAsync(x => x.PrescriptionDraftId == live.Id && !x.IsResolved, ct))
        {
            var flags = await ValidationFlagsAsync(live.Id, ct);
            await tx.RollbackAsync(ct);
            return new EncounterOperationResult(422, "validation_flags", new { validationFlags = flags });
        }
        if (live.Status != EncounterWorkflowStatus.InReview) return await ConflictAsync(tx, "prescription_not_in_review");
        var hash = await HashAsync(liveEncounter, revision, live, ct);
        if (!FixedEquals(revision.ContentHash, hash) || !FixedEquals(live.ContentHash, hash) || !FixedEquals(r.ExpectedHash, hash))
            return await ConflictAsync(tx, "reviewed_hash_stale");
        var existing = await db.ApprovalSnapshots.FirstOrDefaultAsync(x => x.RevisionId == revision.Id && x.PrescriptionDraftId == live.Id, ct);
        if (existing is not null) { await tx.RollbackAsync(ct); return new EncounterOperationResult(200, null, await PayloadAsync(live.EncounterId, ct)); }
        var now = DateTimeOffset.UtcNow;
        var (snapshotJson, snapshotDigest) = await ApprovedContentSnapshotAsync(liveEncounter, revision, live, actor.Dentist.Id, ct);
        var snapshot = new ApprovalSnapshot { Id = Guid.NewGuid(), EncounterId = live.EncounterId, RevisionId = revision.Id, PrescriptionDraftId = live.Id, AuthorizedDentistId = actor.Dentist.Id, ReviewedHash = hash, HashSchemeVersion = ApprovalContentSchemaVersion, ContentSnapshotJson = snapshotJson, ContentDigest = snapshotDigest, ApprovedAtUtc = now };
        db.ApprovalSnapshots.Add(snapshot);
        live.Status = EncounterWorkflowStatus.Approved; liveEncounter.Status = EncounterWorkflowStatus.Approved; revision.SourceState = EncounterWorkflowStatus.Approved;
        liveEncounter.Version++; liveEncounter.UpdatedAtUtc = snapshot.ApprovedAtUtc;
        var documentAsset = new DocumentAsset
        {
            Id = Guid.NewGuid(),
            ClinicId = liveEncounter.ClinicId,
            ApprovalSnapshotId = snapshot.Id,
            TemplateVersion = DocumentTemplateVersion,
            Locale = DocumentLocale,
            Status = DocumentAssetStatus.Queued,
            PrivateKey = $"{Guid.NewGuid():N}.pdf",
            CreatedAtUtc = now
        };
        db.DocumentAssets.Add(documentAsset);
        db.DocumentRenderJobs.Add(new DocumentRenderJob
        {
            Id = Guid.NewGuid(),
            DocumentAssetId = documentAsset.Id,
            Status = DocumentRenderJobStatus.Queued,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        });
        await db.SaveChangesAsync(ct);
        await AuditAsync(liveEncounter.ClinicId, actor.PrincipalId, "PrescriptionApproved", "ApprovalSnapshot", snapshot.Id.ToString(), "Success", $"PrescriptionApproved;v={live.Version};hash={hash[..12]}", correlationId, ct);
        await SaveIdempotencyAsync(actor.PrincipalId, "ApprovePrescription", key, HashRequest(r, prescriptionId), live.Id.ToString(), 200, SerializePayload(await PayloadAsync(live.EncounterId, ct)), ct);
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return new EncounterOperationResult(200, null, await PayloadAsync(live.EncounterId, ct));
    }

    public async Task<EncounterOperationResult> AmendPrescriptionAsync(ClaimsPrincipal user, Guid prescriptionId, AmendPrescriptionRequest r, string key, string correlationId, CancellationToken ct)
    {
        var original = await db.PrescriptionDrafts.AsNoTracking().FirstOrDefaultAsync(x => x.Id == prescriptionId, ct);
        if (original is null) return Error(404, "not_found");
        var encounter = await db.Encounters.AsNoTracking().FirstAsync(x => x.Id == original.EncounterId, ct);
        var actor = await DentistAsync(user, encounter.ClinicId, encounter.PatientRegistrationId, ct);
        if (actor.Error is not null) return actor.Error;
        if (actor.Dentist.Id != encounter.OwningDentistId) return Error(403, "forbidden");
        if (string.IsNullOrWhiteSpace(r.CorrectionReason) || string.IsNullOrWhiteSpace(key)) return Error(400, "correction_reason_and_idempotency_key_required");

        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct); await LockAsync(tx, $"encounter:{encounter.Id}", ct);
        var replay = await ReplayAsync(actor.PrincipalId, "AmendPrescription", key, HashRequest(r, prescriptionId), ct);
        if (replay is not null) { await tx.RollbackAsync(ct); return replay; }
        var currentActor = await DentistAsync(user, encounter.ClinicId, encounter.PatientRegistrationId, ct);
        if (currentActor.Error is not null) return await ConflictAsync(tx, "authorization_revoked", 403);
        var liveOriginal = await db.PrescriptionDrafts.FirstAsync(x => x.Id == prescriptionId, ct);
        if (liveOriginal.Status != EncounterWorkflowStatus.Approved) return await ConflictAsync(tx, "prescription_not_approved");
        var liveEncounter = await db.Encounters.FirstAsync(x => x.Id == liveOriginal.EncounterId, ct);
        var originalRevision = await db.EncounterRevisions.FirstAsync(x => x.Id == liveOriginal.RevisionId, ct);
        var originalSnapshot = await db.ApprovalSnapshots.FirstAsync(x => x.RevisionId == originalRevision.Id && x.PrescriptionDraftId == liveOriginal.Id, ct);
        if (liveOriginal.Version != r.ExpectedVersion) return await ConflictAsync(tx, "prescription_version_stale");
        var now = DateTimeOffset.UtcNow;
        var latest = await db.EncounterRevisions.Where(x => x.EncounterId == liveEncounter.Id).OrderByDescending(x => x.RevisionNumber).FirstAsync(ct);
        liveEncounter.Version++; liveEncounter.Status = EncounterWorkflowStatus.Draft; liveEncounter.UpdatedAtUtc = now;
        var newRevision = new EncounterRevision { Id = Guid.NewGuid(), EncounterId = liveEncounter.Id, RevisionNumber = latest.RevisionNumber + 1, SourceState = EncounterWorkflowStatus.Draft, Findings = r.Findings?.Trim() ?? "", PatientInstructions = r.PatientInstructions?.Trim() ?? "", CorrectionReason = r.CorrectionReason.Trim(), AuthorDentistId = actor.Dentist.Id, ExpectedVersion = liveEncounter.Version, CreatedAtUtc = now, SupersedesRevisionId = originalRevision.Id };
        db.EncounterRevisions.Add(newRevision); await db.SaveChangesAsync(ct);
        var newPrescription = new PrescriptionDraft { Id = Guid.NewGuid(), EncounterId = liveEncounter.Id, RevisionId = newRevision.Id, Status = EncounterWorkflowStatus.Draft, AuthorDentistId = actor.Dentist.Id, ClinicianNotes = "", CorrectionReason = r.CorrectionReason.Trim(), Version = 1, UpdatedAtUtc = now };
        db.PrescriptionDrafts.Add(newPrescription); await db.SaveChangesAsync(ct);
        await ReplaceLinesAsync(newPrescription.Id, r.Lines, ct); await RefreshFlagsAsync(newPrescription, newRevision, ct);
        newPrescription.ContentHash = await HashAsync(liveEncounter, newRevision, newPrescription, ct); newRevision.ContentHash = newPrescription.ContentHash;
        db.AmendmentLinks.Add(new AmendmentLink { Id = Guid.NewGuid(), OriginalRevisionId = originalRevision.Id, NewRevisionId = newRevision.Id, OriginalApprovalSnapshotId = originalSnapshot.Id, CorrectionReason = r.CorrectionReason.Trim(), CreatedByDentistId = actor.Dentist.Id, CreatedAtUtc = now });
        await db.SaveChangesAsync(ct);
        await AuditAsync(liveEncounter.ClinicId, actor.PrincipalId, "PrescriptionAmended", "AmendmentLink", originalRevision.Id.ToString(), "Success", $"PrescriptionAmended;v={liveEncounter.Version};originalPreserved=true", correlationId, ct);
        await SaveIdempotencyAsync(actor.PrincipalId, "AmendPrescription", key, HashRequest(r, prescriptionId), newPrescription.Id.ToString(), 201, SerializePayload(await PayloadAsync(liveEncounter.Id, ct)), ct);
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return new EncounterOperationResult(201, null, await PayloadAsync(liveEncounter.Id, ct));
    }

    public async Task<EncounterOperationResult> ApplyAssistanceFieldsAsync(
        ClaimsPrincipal user,
        Guid encounterId,
        ApplyAssistanceFieldsRequest request,
        string correlationId,
        CancellationToken ct)
    {
        var encounter = await db.Encounters.AsNoTracking().FirstOrDefaultAsync(x => x.Id == encounterId, ct);
        if (encounter is null)
            return Error(404, "not_found");
        var actor = await DentistAsync(user, encounter.ClinicId, encounter.PatientRegistrationId, ct);
        if (actor.Error is not null)
            return actor.Error;
        if (actor.Dentist.Id != encounter.OwningDentistId)
            return Error(403, "forbidden");
        if (request.Fields is null
            || request.Fields.Count == 0
            || request.Fields.Any(field => field.FieldKey is not ("Findings" or "PatientInstructions" or "ClinicianNotes"))
            || request.Fields.Select(field => field.FieldKey).Distinct(StringComparer.Ordinal).Count() != request.Fields.Count)
            return Error(400, "invalid_assistance_fields");

        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        await LockAsync(tx, $"encounter:{encounterId}", ct);
        var currentActor = await DentistAsync(user, encounter.ClinicId, encounter.PatientRegistrationId, ct);
        if (currentActor.Error is not null)
            return await ConflictAsync(tx, "authorization_revoked", 403);

        var live = await db.Encounters.FirstAsync(x => x.Id == encounterId, ct);
        if (live.Status == EncounterWorkflowStatus.Approved)
            return await ConflictAsync(tx, "approved_encounter_requires_amend");
        if (live.Version != request.ExpectedEncounterVersion)
            return await ConflictAsync(tx, "encounter_version_stale");

        var revision = await db.EncounterRevisions.FirstOrDefaultAsync(
            x => x.Id == request.SourceRevisionId && x.EncounterId == encounterId,
            ct);
        if (revision is null
            || revision.SourceState == EncounterWorkflowStatus.Approved
            || !FixedEquals(
                AssistanceCanonicalSource.Sha256(AssistanceCanonicalSource.Build(revision.Findings, revision.PatientInstructions)),
                request.SourceTextHash))
            return await ConflictAsync(tx, "assistance_source_stale");

        var latestRevisionId = await db.EncounterRevisions
            .Where(x => x.EncounterId == encounterId)
            .OrderByDescending(x => x.RevisionNumber)
            .Select(x => x.Id)
            .FirstAsync(ct);
        if (latestRevisionId != revision.Id)
            return await ConflictAsync(tx, "assistance_source_stale");

        var clinicianNotes = request.Fields.SingleOrDefault(field => field.FieldKey == "ClinicianNotes");
        PrescriptionDraft? prescription = null;
        if (clinicianNotes is not null)
        {
            prescription = await db.PrescriptionDrafts.FirstOrDefaultAsync(
                x => x.EncounterId == encounterId && x.RevisionId == revision.Id,
                ct);
            if (prescription is null)
                return await ConflictAsync(tx, "editable_prescription_required", 409);
            if (prescription.Status == EncounterWorkflowStatus.Approved
                || await db.ApprovalSnapshots.AnyAsync(x => x.RevisionId == revision.Id, ct))
                return await ConflictAsync(tx, "approved_revision_requires_amend");
        }

        foreach (var field in request.Fields)
        {
            switch (field.FieldKey)
            {
                case "Findings":
                    revision.Findings = field.Text;
                    break;
                case "PatientInstructions":
                    revision.PatientInstructions = field.Text;
                    break;
                case "ClinicianNotes":
                    prescription!.ClinicianNotes = field.Text;
                    break;
            }
        }

        var now = DateTimeOffset.UtcNow;
        live.Version++;
        live.Status = EncounterWorkflowStatus.Draft;
        live.UpdatedAtUtc = now;
        revision.SourceState = EncounterWorkflowStatus.Draft;
        revision.ExpectedVersion = live.Version;
        if (prescription is not null)
        {
            prescription.Status = EncounterWorkflowStatus.Draft;
            prescription.Version++;
            prescription.UpdatedAtUtc = now;
        }
        await db.SaveChangesAsync(ct);

        if (prescription is not null)
            await RefreshFlagsAsync(prescription, revision, ct);
        var updatedHash = await HashAsync(live, revision, prescription, ct);
        revision.ContentHash = updatedHash;
        if (prescription is not null)
            prescription.ContentHash = updatedHash;
        await db.SaveChangesAsync(ct);
        await AuditAsync(
            live.ClinicId,
            actor.PrincipalId,
            "AssistanceFieldsTransferred",
            "EncounterRevision",
            revision.Id.ToString(),
            "Success",
            $"AssistanceFieldsTransferred;v={live.Version}",
            correlationId,
            ct);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new EncounterOperationResult(200, null, await PayloadAsync(live.Id, ct));
    }

    public async Task<EncounterOperationResult> ListEncountersAsync(ClaimsPrincipal user, int clinicId, Guid patientRegistrationId, CancellationToken ct)
    {
        var actor = await DentistAsync(user, clinicId, patientRegistrationId, ct);
        if (actor.Error is not null) return actor.Error;
        var ids = await db.Encounters.AsNoTracking().Where(x => x.ClinicId == clinicId && x.PatientRegistrationId == patientRegistrationId && x.OwningDentistId == actor.Dentist.Id)
            .OrderByDescending(x => x.CreatedAtUtc).ThenByDescending(x => x.Id).Select(x => x.Id).ToListAsync(ct);
        var list = new List<EncounterDto>();
        foreach (var id in ids) { var item = await PayloadAsync(id, ct); if (item is not null) list.Add(item); }
        return new EncounterOperationResult(200, null, list);
    }

    public async Task<EncounterOperationResult> GetEncounterAsync(ClaimsPrincipal user, Guid encounterId, CancellationToken ct)
    {
        var encounter = await db.Encounters.AsNoTracking().FirstOrDefaultAsync(x => x.Id == encounterId, ct);
        if (encounter is null) return Error(404, "not_found");
        var scope = await scopeAuth.ResolveAsync(user, ct);
        if (!scope.IsAuthenticated || scope.Principal is null) return Error(401, "unauthorized");
        var dentist = await DentistAsync(user, encounter.ClinicId, encounter.PatientRegistrationId, ct);
        if (dentist.Error is null && dentist.Dentist.Id == encounter.OwningDentistId)
            return new EncounterOperationResult(200, null, await PayloadAsync(encounterId, ct));
        if (scope.PatientIdentity is not null)
        {
            var registration = await db.PatientRegistrations.AsNoTracking().FirstOrDefaultAsync(x => x.Id == encounter.PatientRegistrationId, ct);
            var activeClinicGrant = await db.ClinicPatientGrants.AsNoTracking().AnyAsync(x =>
                x.ClinicId == encounter.ClinicId && x.PatientIdentityId == scope.PatientIdentity.PatientIdentityId &&
                x.Status == ClinicPatientGrantStatus.Active && x.RevokedAtUtc == null && x.Clinic!.IsActive, ct);
            if (registration?.PatientIdentityId == scope.PatientIdentity.PatientIdentityId && activeClinicGrant)
            {
                var approvedPayload = await PatientApprovedPayloadAsync(encounterId, ct);
                if (approvedPayload is not null) return new EncounterOperationResult(200, null, approvedPayload);
                return Error(404, "not_found");
            }
        }
        return Error(403, "forbidden");
    }

    private async Task<EncounterOperationResult> MutateAsync(ClaimsPrincipal user, int clinicId, Guid patientId, string key, string operation, object request, CancellationToken ct, Func<ActorAuthorization, Task<(EncounterOperationResult Result, string ResourceId)>> mutation)
    {
        if (string.IsNullOrWhiteSpace(key)) return Error(400, "missing_idempotency_key");
        var actor = await DentistAsync(user, clinicId, patientId, ct);
        if (actor.Error is not null) return actor.Error;
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        await LockAsync(tx, $"encounter:new:{clinicId}:{patientId}", ct);
        var replay = await ReplayAsync(actor.PrincipalId, operation, key, HashRequest(request), ct);
        if (replay is not null) { await tx.RollbackAsync(ct); return replay; }
        var currentActor = await DentistAsync(user, clinicId, patientId, ct);
        if (currentActor.Error is not null) return await ConflictAsync(tx, "authorization_revoked", 403);
        var (result, resourceId) = await mutation(actor);
        await SaveIdempotencyAsync(actor.PrincipalId, operation, key, HashRequest(request), resourceId, result.StatusCode, SerializePayload(result.Payload), ct);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return result;
    }

    private async Task<ActorAuthorization> DentistAsync(ClaimsPrincipal user, int clinicId, Guid patientId, CancellationToken ct)
    {
        var scope = await scopeAuth.ResolveAsync(user, ct);
        if (!scope.IsAuthenticated || scope.Principal is null) return new ActorAuthorization(Guid.Empty, null!, null!, Error(401, "unauthorized"));
        if (!scope.Memberships.Any(x => x.ClinicId == clinicId && x.Capability == nameof(ClinicCapability.Dentist)))
            return new ActorAuthorization(scope.Principal.Id, null!, null!, Error(403, "forbidden"));
        var dentist = await db.DentistProfiles.AsNoTracking().FirstOrDefaultAsync(x => x.ClinicId == clinicId && x.PrincipalId == scope.Principal.Id && x.IsActive, ct);
        if (dentist is null) return new ActorAuthorization(scope.Principal.Id, null!, null!, Error(403, "forbidden"));
        var grant = await db.ClinicPatientCareGrants.AsNoTracking().FirstOrDefaultAsync(x => x.ClinicId == clinicId && x.PatientRegistrationId == patientId && x.DentistProfileId == dentist.Id && x.Status == CareGrantStatus.Active && x.RevokedAtUtc == null && x.Purpose == "direct_care", ct);
        if (grant is null) return new ActorAuthorization(scope.Principal.Id, dentist, null!, Error(403, "care_grant_missing_or_revoked"));
        return new ActorAuthorization(scope.Principal.Id, dentist, grant, null);
    }

    private async Task ReplaceLinesAsync(Guid prescriptionId, IReadOnlyList<MedicationLineRequest>? lines, CancellationToken ct)
    {
        var old = await db.ClinicianMedicationLines.Where(x => x.PrescriptionDraftId == prescriptionId).ToListAsync(ct);
        db.ClinicianMedicationLines.RemoveRange(old); await db.SaveChangesAsync(ct);
        if (lines is null) return;
        foreach (var line in lines.OrderBy(x => x.LineOrder))
            db.ClinicianMedicationLines.Add(new ClinicianMedicationLine { Id = Guid.NewGuid(), PrescriptionDraftId = prescriptionId, LineOrder = line.LineOrder, SyntheticMedicationCode = line.SyntheticMedicationCode?.Trim(), SyntheticMedicationName = line.SyntheticMedicationName?.Trim(), Dose = line.Dose?.Trim(), Frequency = line.Frequency?.Trim(), Duration = line.Duration?.Trim(), Route = line.Route?.Trim(), Instructions = line.Instructions?.Trim() });
        await db.SaveChangesAsync(ct);
    }

    private async Task RefreshFlagsAsync(PrescriptionDraft prescription, EncounterRevision revision, CancellationToken ct)
    {
        var old = await db.PrescriptionValidationFlags.Where(x => x.PrescriptionDraftId == prescription.Id).ToListAsync(ct);
        db.PrescriptionValidationFlags.RemoveRange(old);
        var flags = new List<PrescriptionValidationFlag>();
        void Add(string key, string code) => flags.Add(new PrescriptionValidationFlag { Id = Guid.NewGuid(), PrescriptionDraftId = prescription.Id, FieldKey = key, Severity = "Required", MessageCode = code, IsResolved = false });
        if (string.IsNullOrWhiteSpace(revision.Findings)) Add("findings", "P04_REQUIRED_FINDINGS");
        if (string.IsNullOrWhiteSpace(revision.PatientInstructions)) Add("patient_instructions", "P04_REQUIRED_PATIENT_INSTRUCTIONS");
        var lines = await db.ClinicianMedicationLines.Where(x => x.PrescriptionDraftId == prescription.Id).OrderBy(x => x.LineOrder).ToListAsync(ct);
        foreach (var line in lines)
        {
            if (string.IsNullOrWhiteSpace(line.SyntheticMedicationCode) && string.IsNullOrWhiteSpace(line.SyntheticMedicationName)) Add($"line[{line.LineOrder}].synthetic_medication", "P04_REQUIRED_SYNTHETIC_MEDICATION");
            if (string.IsNullOrWhiteSpace(line.Dose)) Add($"line[{line.LineOrder}].dose", "P04_REQUIRED_DOSE");
            if (string.IsNullOrWhiteSpace(line.Frequency)) Add($"line[{line.LineOrder}].frequency", "P04_REQUIRED_FREQUENCY");
            if (string.IsNullOrWhiteSpace(line.Duration)) Add($"line[{line.LineOrder}].duration", "P04_REQUIRED_DURATION");
            if (string.IsNullOrWhiteSpace(line.Route)) Add($"line[{line.LineOrder}].route", "P04_REQUIRED_ROUTE");
        }
        db.PrescriptionValidationFlags.AddRange(flags); await db.SaveChangesAsync(ct);
    }

    private async Task<string> HashAsync(Encounter encounter, EncounterRevision revision, PrescriptionDraft? prescription, CancellationToken ct)
    {
        var lines = prescription is null ? new List<ClinicianMedicationLine>() : await db.ClinicianMedicationLines.AsNoTracking().Where(x => x.PrescriptionDraftId == prescription.Id).OrderBy(x => x.LineOrder).ToListAsync(ct);
        var canonical = new
        {
            encounter.ClinicId, encounter.PatientRegistrationId, encounter.OwningDentistId, encounter.CareGrantId, encounter.Version, encounter.Status,
            Revision = new { revision.Id, revision.RevisionNumber, revision.SourceState, revision.Findings, revision.PatientInstructions, revision.CorrectionReason, revision.AuthorDentistId, revision.ExpectedVersion },
            Prescription = prescription is null ? null : new { prescription.Id, prescription.AuthorDentistId, prescription.ClinicianNotes, prescription.CorrectionReason, prescription.Version, prescription.Status },
            Lines = lines.Select(x => new { x.LineOrder, x.SyntheticMedicationCode, x.SyntheticMedicationName, x.Dose, x.Frequency, x.Duration, x.Route, x.Instructions })
        };
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(canonical))));
    }

    private async Task<(string Json, string Digest)> ApprovedContentSnapshotAsync(Encounter encounter, EncounterRevision revision, PrescriptionDraft prescription, Guid authorizedDentistId, CancellationToken ct)
    {
        var lines = await db.ClinicianMedicationLines.AsNoTracking()
            .Where(x => x.PrescriptionDraftId == prescription.Id)
            .OrderBy(x => x.LineOrder)
            .Select(x => new ApprovedMedicationLine(
                x.LineOrder, x.SyntheticMedicationCode, x.SyntheticMedicationName, x.Dose,
                x.Frequency, x.Duration, x.Route, x.Instructions))
            .ToListAsync(ct);

        var content = new ApprovedPrescriptionContent(
            ApprovalContentSchemaVersion,
            encounter.ClinicId,
            encounter.Id,
            encounter.PatientRegistrationId,
            revision.Id,
            revision.RevisionNumber,
            prescription.Id,
            authorizedDentistId,
            revision.Findings,
            revision.PatientInstructions,
            prescription.ClinicianNotes,
            lines);
        var json = JsonSerializer.Serialize(content, SnapshotJson);
        var digest = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(json)));
        return (json, digest);
    }

    private sealed record ApprovedPrescriptionContent(
        int SchemaVersion,
        int ClinicId,
        Guid EncounterId,
        Guid PatientRegistrationId,
        Guid RevisionId,
        int RevisionNumber,
        Guid PrescriptionDraftId,
        Guid AuthorizedDentistId,
        string Findings,
        string PatientInstructions,
        string ClinicianNotes,
        IReadOnlyList<ApprovedMedicationLine> Lines);

    private sealed record ApprovedMedicationLine(
        int LineOrder,
        string? SyntheticMedicationCode,
        string? SyntheticMedicationName,
        string? Dose,
        string? Frequency,
        string? Duration,
        string? Route,
        string? Instructions);

    private async Task<EncounterDto?> PayloadAsync(Guid encounterId, CancellationToken ct)
    {
        var e = await db.Encounters.AsNoTracking().FirstOrDefaultAsync(x => x.Id == encounterId, ct);
        if (e is null) return null;
        var revisions = await db.EncounterRevisions.AsNoTracking().Where(x => x.EncounterId == encounterId).OrderBy(x => x.RevisionNumber).Select(x => new EncounterRevisionDto(x.Id, x.RevisionNumber, x.SourceState.ToString(), x.Findings, x.PatientInstructions, x.CorrectionReason, x.AuthorDentistId, x.ContentHash, x.ExpectedVersion, x.CreatedAtUtc, x.SupersedesRevisionId)).ToListAsync(ct);
        var prescriptions = new List<PrescriptionDraftDto>();
        foreach (var p in await db.PrescriptionDrafts.AsNoTracking().Where(x => x.EncounterId == encounterId).OrderBy(x => x.UpdatedAtUtc).ThenBy(x => x.Id).ToListAsync(ct))
        {
            var lines = await db.ClinicianMedicationLines.AsNoTracking().Where(x => x.PrescriptionDraftId == p.Id).OrderBy(x => x.LineOrder).Select(x => new MedicationLineDto(x.Id, x.LineOrder, x.SyntheticMedicationCode, x.SyntheticMedicationName, x.Dose, x.Frequency, x.Duration, x.Route, x.Instructions)).ToListAsync(ct);
            var flags = await db.PrescriptionValidationFlags.AsNoTracking().Where(x => x.PrescriptionDraftId == p.Id).OrderBy(x => x.FieldKey).Select(x => new ValidationFlagDto(x.FieldKey, x.Severity, x.MessageCode, x.IsResolved)).ToListAsync(ct);
            prescriptions.Add(new PrescriptionDraftDto(p.Id, p.EncounterId, p.RevisionId, p.Status.ToString(), p.AuthorDentistId, p.ClinicianNotes, p.Version, p.ContentHash, p.UpdatedAtUtc, lines, flags));
        }
        var snapshots = await db.ApprovalSnapshots.AsNoTracking().Where(x => x.EncounterId == encounterId).OrderBy(x => x.ApprovedAtUtc).ThenBy(x => x.Id).Select(x => new ApprovalSnapshotDto(x.Id, x.EncounterId, x.RevisionId, x.PrescriptionDraftId, x.AuthorizedDentistId, x.ReviewedHash, x.ApprovedAtUtc)).ToListAsync(ct);
        var snapshotIds = snapshots.Select(x => x.Id).ToHashSet();
        var links = await db.AmendmentLinks.AsNoTracking().Where(x => snapshotIds.Contains(x.OriginalApprovalSnapshotId)).OrderBy(x => x.CreatedAtUtc).ThenBy(x => x.Id).Select(x => new AmendmentLinkDto(x.Id, x.OriginalRevisionId, x.NewRevisionId, x.OriginalApprovalSnapshotId, x.CorrectionReason, x.CreatedByDentistId, x.CreatedAtUtc)).ToListAsync(ct);
        return new EncounterDto(e.Id, e.ClinicId, e.PatientRegistrationId, e.OwningDentistId, e.CareGrantId, e.Status.ToString(), e.Version, e.CreatedAtUtc, e.UpdatedAtUtc, revisions, prescriptions, snapshots, links);
    }

    private async Task<IReadOnlyList<ValidationFlagDto>> ValidationFlagsAsync(Guid prescriptionId, CancellationToken ct)
        => await db.PrescriptionValidationFlags.AsNoTracking()
            .Where(x => x.PrescriptionDraftId == prescriptionId && !x.IsResolved)
            .OrderBy(x => x.FieldKey)
            .Select(x => new ValidationFlagDto(x.FieldKey, x.Severity, x.MessageCode, x.IsResolved))
            .ToListAsync(ct);

    private async Task<EncounterDto?> PatientApprovedPayloadAsync(Guid encounterId, CancellationToken ct)
    {
        var full = await PayloadAsync(encounterId, ct);
        if (full is null) return null;
        var snapshots = full.ApprovalSnapshots;
        if (snapshots.Count == 0) return null;
        var approvedRevisionIds = snapshots.Select(x => x.RevisionId).ToHashSet();
        var approvedPrescriptionIds = snapshots.Select(x => x.PrescriptionDraftId).ToHashSet();
        return full with
        {
            Status = nameof(EncounterWorkflowStatus.Approved),
            Revisions = full.Revisions.Where(x => approvedRevisionIds.Contains(x.Id)).ToList(),
            Prescriptions = full.Prescriptions.Where(x => approvedPrescriptionIds.Contains(x.Id)).ToList(),
            AmendmentLinks = full.AmendmentLinks.Where(x => approvedRevisionIds.Contains(x.OriginalRevisionId) && approvedRevisionIds.Contains(x.NewRevisionId)).ToList()
        };
    }

    private async Task<EncounterOperationResult?> ReplayAsync(Guid principalId, string operation, string key, string requestHash, CancellationToken ct)
    {
        var record = await db.IdempotencyRecords.AsNoTracking().FirstOrDefaultAsync(x => x.ActorKey == $"principal:{principalId}" && x.Operation == operation && x.IdempotencyKey == key.Trim(), ct);
        if (record is null) return null;
        if (!FixedEquals(record.RequestHash, requestHash)) return Error(409, "idempotency_payload_mismatch");
        var payload = JsonSerializer.Deserialize<object>(record.ResponseBodyJson);
        return new EncounterOperationResult(record.ResponseStatusCode, null, payload);
    }

    private async Task SaveIdempotencyAsync(Guid principalId, string operation, string key, string hash, string resourceId, int statusCode, string body, CancellationToken ct)
    {
        db.IdempotencyRecords.Add(new IdempotencyRecord { ActorKey = $"principal:{principalId}", Operation = operation, IdempotencyKey = key.Trim(), RequestHash = hash, ResourceId = resourceId, ResponseStatusCode = statusCode, ResponseBodyJson = body, CreatedAtUtc = DateTimeOffset.UtcNow });
        await Task.CompletedTask;
    }

    private async Task LockAsync(IDbContextTransaction tx, string resource, CancellationToken ct)
    {
        await using var cmd = db.Database.GetDbConnection().CreateCommand();
        cmd.Transaction = tx.GetDbTransaction();
        cmd.CommandText = "DECLARE @r int; EXEC @r = sp_getapplock @Resource=@Resource, @LockMode='Exclusive', @LockOwner='Transaction', @LockTimeout=15000; SELECT @r;";
        var p = cmd.CreateParameter(); p.ParameterName = "@Resource"; p.Value = resource; cmd.Parameters.Add(p);
        var result = Convert.ToInt32(await cmd.ExecuteScalarAsync(ct));
        if (result < 0) throw new InvalidOperationException("P04 encounter workflow app lock unavailable");
    }

    private async Task<EncounterOperationResult> ConflictAsync(IDbContextTransaction tx, string code, int status = 409)
    {
        await tx.RollbackAsync();
        return Error(status, code);
    }

    private async Task AuditAsync(int clinicId, Guid actorId, string action, string resourceType, string resourceId, string outcome, string reason, string correlationId, CancellationToken ct)
    {
        db.AuditEvents.Add(new AuditEvent { ClinicId = clinicId, ActorPrincipalId = actorId, Action = action, ResourceType = resourceType, ResourceId = resourceId, Outcome = outcome, Reason = reason, CorrelationId = correlationId, OccurredAtUtc = DateTimeOffset.UtcNow });
        await db.SaveChangesAsync(ct);
    }

    private static string HashRequest(params object[] parts)
        => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(parts))));

    private static string SerializePayload(object? payload) => JsonSerializer.Serialize(payload, WebJson);
    private static bool FixedEquals(string? left, string? right)
    {
        if (string.IsNullOrEmpty(left) || string.IsNullOrEmpty(right) || left.Length != right.Length) return false;
        return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(left), Encoding.UTF8.GetBytes(right));
    }

    private static EncounterOperationResult Error(int status, string code) => new(status, code, null);

    private sealed record ActorAuthorization(Guid PrincipalId, DentistProfile Dentist, ClinicPatientCareGrant CareGrant, EncounterOperationResult? Error);

    public async Task<EncounterOperationResult> ReviewPrescriptionAsync(ClaimsPrincipal user, Guid prescriptionId, ReviewPrescriptionRequest r, string key, string correlationId, CancellationToken ct)
        => await TransitionReviewAsync(user, prescriptionId, r, key, correlationId, false, ct);

    public async Task<EncounterOperationResult> RejectPrescriptionAsync(ClaimsPrincipal user, Guid prescriptionId, ReviewPrescriptionRequest r, string key, string correlationId, CancellationToken ct)
        => await TransitionReviewAsync(user, prescriptionId, r, key, correlationId, true, ct);

    private async Task<EncounterOperationResult> TransitionReviewAsync(ClaimsPrincipal user, Guid prescriptionId, ReviewPrescriptionRequest r, string key, string correlationId, bool reject, CancellationToken ct)
    {
        var prescription = await db.PrescriptionDrafts.AsNoTracking().FirstOrDefaultAsync(x => x.Id == prescriptionId, ct);
        if (prescription is null) return Error(404, "not_found");
        var encounter = await db.Encounters.AsNoTracking().FirstAsync(x => x.Id == prescription.EncounterId, ct);
        var actor = await DentistAsync(user, encounter.ClinicId, encounter.PatientRegistrationId, ct);
        if (actor.Error is not null) return actor.Error;
        if (actor.Dentist.Id != encounter.OwningDentistId) return Error(403, "forbidden");
        if (string.IsNullOrWhiteSpace(key)) return Error(400, "missing_idempotency_key");
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct); await LockAsync(tx, $"encounter:{encounter.Id}", ct);
        var operation = reject ? "RejectPrescription" : "ReviewPrescription";
        var replay = await ReplayAsync(actor.PrincipalId, operation, key, HashRequest(r, prescriptionId), ct);
        if (replay is not null) { await tx.RollbackAsync(ct); return replay; }
        var currentActor = await DentistAsync(user, encounter.ClinicId, encounter.PatientRegistrationId, ct);
        if (currentActor.Error is not null) return await ConflictAsync(tx, "authorization_revoked", 403);
        var live = await db.PrescriptionDrafts.FirstAsync(x => x.Id == prescriptionId, ct);
        var liveEncounter = await db.Encounters.FirstAsync(x => x.Id == live.EncounterId, ct);
        var revision = await db.EncounterRevisions.FirstAsync(x => x.Id == live.RevisionId, ct);
        if (live.Version != r.ExpectedVersion) return await ConflictAsync(tx, "prescription_version_stale");
        if (live.Status == EncounterWorkflowStatus.Approved) return await ConflictAsync(tx, "already_approved");
        if (await db.ApprovalSnapshots.AnyAsync(x => x.RevisionId == revision.Id, ct))
            return await ConflictAsync(tx, "approved_revision_requires_amend");
        if (reject)
        {
            if (live.Status != EncounterWorkflowStatus.InReview) return await ConflictAsync(tx, "prescription_not_in_review");
            live.Status = EncounterWorkflowStatus.Rejected; liveEncounter.Status = EncounterWorkflowStatus.Rejected; revision.SourceState = EncounterWorkflowStatus.Rejected;
            live.CorrectionReason = r.CorrectionReason?.Trim(); revision.CorrectionReason = r.CorrectionReason?.Trim();
        }
        else
        {
            if (live.Status != EncounterWorkflowStatus.Draft) return await ConflictAsync(tx, "rejected_prescription_requires_draft_rework");
            await RefreshFlagsAsync(live, revision, ct);
            if (await db.PrescriptionValidationFlags.AnyAsync(x => x.PrescriptionDraftId == live.Id && !x.IsResolved, ct))
            {
                var flags = await ValidationFlagsAsync(live.Id, ct);
                await tx.RollbackAsync(ct);
                return new EncounterOperationResult(422, "validation_flags", new { validationFlags = flags });
            }
            live.Status = EncounterWorkflowStatus.InReview; liveEncounter.Status = EncounterWorkflowStatus.InReview; revision.SourceState = EncounterWorkflowStatus.InReview;
        }
        live.UpdatedAtUtc = DateTimeOffset.UtcNow;
        liveEncounter.Version++;
        liveEncounter.UpdatedAtUtc = live.UpdatedAtUtc;
        await db.SaveChangesAsync(ct);
        if (!reject)
        {
            var reviewedHash = await HashAsync(liveEncounter, revision, live, ct);
            live.ContentHash = reviewedHash;
            revision.ContentHash = reviewedHash;
            await db.SaveChangesAsync(ct);
        }
        var action = reject ? "PrescriptionRejected" : "PrescriptionSubmittedForReview";
        var status = reject ? "Rejected" : "InReview";
        await AuditAsync(liveEncounter.ClinicId, actor.PrincipalId, action, "PrescriptionDraft", live.Id.ToString(), "Success", $"{action};v={live.Version};status={status}", correlationId, ct);
        await SaveIdempotencyAsync(actor.PrincipalId, operation, key, HashRequest(r, prescriptionId), live.Id.ToString(), 200, SerializePayload(await PayloadAsync(live.EncounterId, ct)), ct);
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return new EncounterOperationResult(200, null, await PayloadAsync(live.EncounterId, ct));
    }
}
