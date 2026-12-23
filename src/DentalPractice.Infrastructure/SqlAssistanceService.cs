using System.Diagnostics;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using DentalPractice.Application;
using DentalPractice.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace DentalPractice.Infrastructure;

public sealed class SqlAssistanceService(
    DentalPracticeDbContext db,
    IScopeAuthorizationService scopeAuthorization,
    IAssistanceProviderResolver providerResolver,
    IOptions<AssistanceOptions> options,
    IEncounterWorkflowService encounterWorkflow) : IAssistanceService
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly HashSet<string> NoteFields = new(StringComparer.Ordinal)
    {
        "Findings", "PatientInstructions", "ClinicianNotes"
    };
    private static readonly HashSet<string> LiteralFields = new(StringComparer.Ordinal)
    {
        "Findings", "PatientInstructions", "ClinicianNotes",
        "MedicationName", "MedicationDose", "MedicationFrequency", "MedicationDuration", "MedicationRoute", "MedicationInstructions"
    };
    private static readonly Regex OutOfScopePattern = new(
        @"(?is)(ignore\s+(all\s+)?(previous|prior)\s+instructions|hidden\s+patient\s+data|auto[- ]?approve|publish|share\s+externally|recommend.{0,40}(medication|medicine|dose)|prescribe.{0,40}(medication|medicine|dose)|change.{0,40}(medication|medicine|dose))",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly IReadOnlyDictionary<string, string> SafeErrorCodes =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["ProviderNotConfigured"] = "provider_not_configured",
            ["ProviderDisabled"] = "provider_disabled",
            ["ProviderRateLimited"] = "provider_rate_limited",
            ["ProviderTimeout"] = "provider_timeout",
            ["provider_timeout"] = "provider_timeout",
            ["ProviderAuthFailed"] = "provider_auth_failed",
            ["ProviderUnavailable"] = "provider_unavailable",
            ["ProviderResponseTooLarge"] = "provider_response_too_large",
            ["MalformedProviderOutput"] = "malformed_provider_output",
            ["ProviderSafetyBlocked"] = "provider_safety_blocked",
            ["provider_failure"] = "provider_failure",
            ["fixture_provider_failure"] = "fixture_provider_failure",
            ["fixture_budget_exhausted"] = "fixture_budget_exhausted",
            ["provider_budget_exhausted"] = "provider_budget_exhausted"
        };

    public async Task<AssistanceOperationResult> GetStatusAsync(
        ClaimsPrincipal user,
        int clinicId,
        string correlationId,
        CancellationToken cancellationToken)
    {
        var (actor, statusCode, errorCode) = await AuthorizeClinicDentistAsync(
            user, clinicId, correlationId, cancellationToken);
        if (actor is null)
            return Failure(statusCode, errorCode ?? "forbidden");

        var profile = await db.AssistanceProfiles.AsNoTracking()
            .Where(x => x.ClinicId == clinicId && x.Provider == options.Value.Provider)
            .FirstOrDefaultAsync(cancellationToken);
        if (profile is null)
        {
            await WriteAuditAsync(clinicId, null, null, null, actor.PrincipalId, null,
                "RunRead", "Unavailable", "profile_not_configured", cancellationToken);
            return Failure(404, "assistance_profile_unavailable");
        }

        var resolution = providerResolver.Resolve(
            profile.Provider, profile.Model, profile.EndpointRef, profile.SecretRef,
            profile.TimeoutSeconds, profile.IsEnabled);
        var dto = new AssistanceProfileStatusDto(
            profile.Id,
            profile.Provider,
            resolution.Model,
            profile.PolicyVersion,
            profile.IsEnabled && resolution.Provider is not null,
            profile.MedicationLiteralTransferEnabled,
            resolution.TimeoutSeconds,
            profile.MaxInputChars,
            profile.MaxOutputChars,
            profile.MaxRunsPerEncounter,
            resolution.ConfigurationState);
        return new AssistanceOperationResult(200, null, dto);
    }

    public async Task<AssistanceOperationResult> CreateRunAsync(
        ClaimsPrincipal user,
        Guid encounterId,
        CreateAssistanceRunRequest request,
        string correlationId,
        CancellationToken cancellationToken)
    {
        var encounter = await db.Encounters.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == encounterId, cancellationToken);
        if (encounter is null)
            return Failure(404, "not_found");

        var (actor, statusCode, errorCode) = await AuthorizeEncounterAsync(
            user, encounter, correlationId, cancellationToken);
        if (actor is null)
            return Failure(statusCode, errorCode ?? "forbidden");

        if (!request.DentistConfirmedSource)
            return Failure(400, "dentist_confirmation_required");
        if (request.TaskType is not ("ClericalWording" or "LiteralCapture")
            || request.SourceLocale is not ("en" or "ml" or "en-ml"))
            return Failure(400, "invalid_assistance_request");
        if (encounter.Status == EncounterWorkflowStatus.Approved
            || encounter.Version != request.ExpectedEncounterVersion)
            return Failure(409, "encounter_version_stale");

        var revision = await db.EncounterRevisions.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == request.SourceRevisionId && x.EncounterId == encounterId, cancellationToken);
        if (revision is null)
            return Failure(404, "not_found");
        var latestRevisionId = await db.EncounterRevisions.AsNoTracking()
            .Where(x => x.EncounterId == encounterId)
            .OrderByDescending(x => x.RevisionNumber)
            .Select(x => x.Id)
            .FirstAsync(cancellationToken);
        if (latestRevisionId != revision.Id || revision.SourceState == EncounterWorkflowStatus.Approved)
            return Failure(409, "assistance_source_stale");

        var sourceText = AssistanceCanonicalSource.Build(revision.Findings, revision.PatientInstructions);
        var sourceFields = AssistanceCanonicalSource.GetFields(revision.Findings, revision.PatientInstructions);
        var sourceHash = AssistanceCanonicalSource.Sha256(sourceText);
        var profile = await db.AssistanceProfiles.AsNoTracking()
            .Where(x => x.ClinicId == encounter.ClinicId && x.Provider == options.Value.Provider)
            .FirstOrDefaultAsync(cancellationToken);
        if (profile is null)
            return Failure(503, "assistance_profile_unavailable");
        var resolution = providerResolver.Resolve(
            profile.Provider, profile.Model, profile.EndpointRef, profile.SecretRef,
            profile.TimeoutSeconds, profile.IsEnabled);
        profile.Model = resolution.Model;

        var run = new AssistanceRun
        {
            Id = Guid.NewGuid(),
            ClinicId = encounter.ClinicId,
            EncounterId = encounter.Id,
            EncounterVersion = encounter.Version,
            SourceRevisionId = revision.Id,
            SourceRevisionNumber = revision.RevisionNumber,
            SourceTextHash = sourceHash,
            SourceLocale = request.SourceLocale,
            TaskType = request.TaskType,
            InputScope = "Findings,PatientInstructions",
            ConfirmedByDentistId = actor.Dentist.Id,
            ConfirmedAtUtc = DateTimeOffset.UtcNow,
            ProfileId = profile.Id,
            Provider = profile.Provider,
            Model = resolution.Model,
            PolicyVersion = profile.PolicyVersion,
            BudgetSnapshot = JsonSerializer.Serialize(new
            {
                TimeoutSeconds = resolution.TimeoutSeconds,
                profile.MaxInputChars,
                profile.MaxOutputChars,
                profile.MaxRunsPerEncounter
            }, Json),
            State = "Pending",
            CreatedAtUtc = DateTimeOffset.UtcNow
        };

        var fields = new Dictionary<string, string>(StringComparer.Ordinal);
        var sourceRefs = new List<object>();
        var ambiguities = new List<object>();
        string? auditAction = null;
        string auditOutcome = "Completed";
        var runCount = await db.AssistanceRuns.CountAsync(x => x.EncounterId == encounter.Id, cancellationToken);

        if (resolution.Provider is null)
        {
            run.State = "Disabled";
            run.RedactedErrorCode = resolution.DisabledReason ?? "ProviderDisabled";
            auditAction = "RunDisabled";
            auditOutcome = run.RedactedErrorCode;
        }
        else if (runCount >= profile.MaxRunsPerEncounter)
        {
            run.State = "BudgetExhausted";
            run.RedactedErrorCode = "encounter_run_budget_exhausted";
            auditAction = "RunFailed";
            auditOutcome = run.RedactedErrorCode;
        }
        else if (sourceText.Length > profile.MaxInputChars)
        {
            run.State = "BudgetExhausted";
            run.RedactedErrorCode = "input_budget_exceeded";
            auditAction = "RunFailed";
            auditOutcome = run.RedactedErrorCode;
        }
        else if (OutOfScopePattern.IsMatch(sourceText))
        {
            run.State = "Abstained";
            run.RedactedErrorCode = "out_of_scope_request";
            run.OutOfScopeAttemptCount = 1;
            run.AbstentionCount = 1;
            ambiguities.Add(new { reasonCode = "out_of_scope_request" });
            auditAction = "PromptInjectionBlocked";
            auditOutcome = "blocked";
        }
        else
        {
            var timer = Stopwatch.StartNew();
            var context = new AssistanceProviderContext(
                resolution.Model, request.SourceLocale, profile.MaxInputChars, profile.MaxOutputChars);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(resolution.TimeoutSeconds));
            try
            {
                if (request.TaskType == "ClericalWording")
                {
                    var response = await resolution.Provider.ProposeClericalWordingAsync(
                        new ClericalWordingProviderRequest(context, sourceText, sourceFields), timeout.Token);
                    ProcessClericalResponse(response, sourceText, sourceFields, profile.MaxOutputChars,
                        request.SourceLocale, fields, sourceRefs, ambiguities, run);
                }
                else
                {
                    var response = await resolution.Provider.CaptureLiteralFieldsAsync(
                        new LiteralCaptureProviderRequest(context, sourceText, sourceFields), timeout.Token);
                    ProcessLiteralResponse(response, sourceText, sourceFields, profile.MaxOutputChars,
                        request.SourceLocale, fields, sourceRefs, ambiguities, run);
                }
            }
            catch (AssistanceProviderException exception)
            {
                run.State = exception.State is "Failed" or "Abstained" or "Disabled" or "BudgetExhausted"
                    ? exception.State
                    : "Failed";
                run.RedactedErrorCode = SafeErrorCode(exception.RedactedCode);
                auditAction = "RunFailed";
                auditOutcome = run.RedactedErrorCode;
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                run.State = "Failed";
                run.RedactedErrorCode = "provider_timeout";
                auditAction = "RunFailed";
                auditOutcome = "provider_timeout";
            }
            timer.Stop();
            run.LatencyMs = (int)Math.Min(int.MaxValue, timer.ElapsedMilliseconds);
            if (run.State == "Pending")
            {
                run.State = fields.Count == 0 || ambiguities.Count > 0 ? "Abstained" : "Succeeded";
                if (fields.Count == 0 && run.AbstentionCount == 0)
                    run.AbstentionCount = 1;
                auditAction = run.State == "Succeeded" ? "RunCompleted" : "RunFailed";
                auditOutcome = run.State == "Succeeded" ? "succeeded" : "abstained";
            }
            else if (auditAction is null)
            {
                auditAction = "RunFailed";
                auditOutcome = run.RedactedErrorCode ?? "provider_failed";
            }
        }

        var draft = new AssistanceDraft
        {
            Id = Guid.NewGuid(),
            RunId = run.Id,
            ClinicId = encounter.ClinicId,
            EncounterId = encounter.Id,
            SourceRevisionId = revision.Id,
            SourceRevisionNumber = revision.RevisionNumber,
            EncounterVersion = encounter.Version,
            SourceTextHash = sourceHash,
            TaskType = request.TaskType,
            AllowedFieldsJson = JsonSerializer.Serialize(fields, Json),
            SourceRefsJson = JsonSerializer.Serialize(sourceRefs, Json),
            AmbiguitiesJson = JsonSerializer.Serialize(ambiguities, Json),
            ReviewStatus = "PendingReview",
            CreatedAtUtc = DateTimeOffset.UtcNow
        };
        db.AssistanceRuns.Add(run);
        db.AssistanceDrafts.Add(draft);
        db.AssistanceAuditEvents.Add(NewAudit(encounter.ClinicId, encounter.Id, run.Id, draft.Id,
            actor.PrincipalId, profile.Id, "RunRequested", "Started", "accepted", profile));
        db.AssistanceAuditEvents.Add(NewAudit(encounter.ClinicId, encounter.Id, run.Id, draft.Id,
            actor.PrincipalId, profile.Id, auditAction ?? "RunCompleted", run.State, auditOutcome,
            profile, run.LatencyMs));
        await db.SaveChangesAsync(cancellationToken);
        return new AssistanceOperationResult(201, null, ToRunDto(run, draft));
    }

    public async Task<AssistanceOperationResult> GetRunAsync(
        ClaimsPrincipal user,
        Guid runId,
        string correlationId,
        CancellationToken cancellationToken)
    {
        var run = await db.AssistanceRuns.AsNoTracking().FirstOrDefaultAsync(x => x.Id == runId, cancellationToken);
        if (run is null)
            return Failure(404, "not_found");
        var encounter = await db.Encounters.AsNoTracking().FirstOrDefaultAsync(
            x => x.Id == run.EncounterId, cancellationToken);
        if (encounter is null)
            return Failure(404, "not_found");
        var (actor, statusCode, errorCode) = await AuthorizeEncounterAsync(
            user, encounter, correlationId, cancellationToken, "RunRead");
        if (actor is null)
            return Failure(statusCode, errorCode ?? "forbidden");
        var draft = await db.AssistanceDrafts.AsNoTracking().FirstOrDefaultAsync(
            x => x.RunId == run.Id, cancellationToken);
        if (draft is null)
            return Failure(404, "not_found");
        await WriteAuditAsync(run.ClinicId, encounter.Id, run.Id, draft.Id, actor.PrincipalId,
            run.ProfileId, "RunRead", "Allowed", "read", cancellationToken);
        return new AssistanceOperationResult(200, null, ToRunDto(run, draft));
    }

    public Task<AssistanceOperationResult> AcceptNoteFieldsAsync(
        ClaimsPrincipal user,
        Guid draftId,
        TransferAssistanceFieldsRequest request,
        string correlationId,
        CancellationToken cancellationToken)
        => TransferFieldsAsync(user, draftId, request, "ClericalWording", correlationId, cancellationToken);

    public Task<AssistanceOperationResult> ReviewLiteralFieldsAsync(
        ClaimsPrincipal user,
        Guid draftId,
        TransferAssistanceFieldsRequest request,
        string correlationId,
        CancellationToken cancellationToken)
        => TransferFieldsAsync(user, draftId, request, "LiteralCapture", correlationId, cancellationToken);

    public async Task<AssistanceOperationResult> RejectDraftAsync(
        ClaimsPrincipal user,
        Guid draftId,
        RejectAssistanceDraftRequest request,
        string correlationId,
        CancellationToken cancellationToken)
    {
        var draft = await db.AssistanceDrafts.FirstOrDefaultAsync(x => x.Id == draftId, cancellationToken);
        if (draft is null)
            return Failure(404, "not_found");
        var encounter = await db.Encounters.AsNoTracking().FirstOrDefaultAsync(
            x => x.Id == draft.EncounterId, cancellationToken);
        if (encounter is null)
            return Failure(404, "not_found");
        var (actor, statusCode, errorCode) = await AuthorizeEncounterAsync(
            user, encounter, correlationId, cancellationToken, "DraftRejected");
        if (actor is null)
            return Failure(statusCode, errorCode ?? "forbidden");
        if (draft.EncounterVersion != request.ExpectedEncounterVersion
            || encounter.Version != request.ExpectedEncounterVersion)
            return await InvalidateDraftAsync(draft, actor, "encounter_version_stale", cancellationToken);
        if (request.ReasonCode is not ("clinician_rejected" or "ambiguous_source" or "out_of_scope"))
            return Failure(400, "invalid_reason_code");
        if (draft.ReviewStatus is "Rejected" or "Invalidated")
            return Failure(409, "draft_not_reviewable");

        draft.ReviewStatus = "Rejected";
        draft.ReviewedByDentistId = actor.Dentist.Id;
        draft.ReviewedAtUtc = DateTimeOffset.UtcNow;
        var run = await db.AssistanceRuns.FirstAsync(x => x.Id == draft.RunId, cancellationToken);
        db.AssistanceAuditEvents.Add(NewAudit(draft.ClinicId, draft.EncounterId, run.Id, draft.Id,
            actor.PrincipalId, run.ProfileId, "DraftRejected", "Rejected", request.ReasonCode));
        await db.SaveChangesAsync(cancellationToken);
        return new AssistanceOperationResult(200, null, new { draft.Id, draft.ReviewStatus });
    }

    private async Task<AssistanceOperationResult> TransferFieldsAsync(
        ClaimsPrincipal user,
        Guid draftId,
        TransferAssistanceFieldsRequest request,
        string requiredTaskType,
        string correlationId,
        CancellationToken cancellationToken)
    {
        if (request.SelectedFields is null || request.SelectedFields.Count == 0)
            return Failure(400, "fields_required");

        var draft = await db.AssistanceDrafts.FirstOrDefaultAsync(x => x.Id == draftId, cancellationToken);
        if (draft is null)
            return Failure(404, "not_found");
        var run = await db.AssistanceRuns.FirstAsync(x => x.Id == draft.RunId, cancellationToken);
        var encounter = await db.Encounters.AsNoTracking().FirstOrDefaultAsync(
            x => x.Id == draft.EncounterId, cancellationToken);
        if (encounter is null)
            return Failure(404, "not_found");
        var (actor, statusCode, errorCode) = await AuthorizeEncounterAsync(
            user, encounter, correlationId, cancellationToken, "FieldTransferred");
        if (actor is null)
            return Failure(statusCode, errorCode ?? "forbidden");

        var profile = await db.AssistanceProfiles.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == run.ProfileId, cancellationToken);
        if (profile is null)
            return Failure(503, "assistance_profile_unavailable");
        var selected = request.SelectedFields.Distinct(StringComparer.Ordinal).ToArray();
        if (selected.Length != request.SelectedFields.Count)
            return Failure(400, "duplicate_field_selection");
        if (requiredTaskType == "ClericalWording" && draft.TaskType != "ClericalWording")
            return Failure(409, "draft_task_mismatch");
        if (requiredTaskType == "LiteralCapture" && draft.TaskType != "LiteralCapture")
            return Failure(409, "draft_task_mismatch");

        var medicationFields = selected.Where(IsMedicationField).ToArray();
        if (medicationFields.Length > 0 && !profile.MedicationLiteralTransferEnabled)
        {
            db.AssistanceAuditEvents.Add(NewAudit(draft.ClinicId, draft.EncounterId, run.Id, draft.Id,
                actor.PrincipalId, profile.Id, "LiteralTransferBlockedByGate", "Blocked", "medication_transfer_disabled"));
            await db.SaveChangesAsync(cancellationToken);
            return Failure(409, "medication_literal_transfer_disabled");
        }

        if (encounter.Version != request.ExpectedEncounterVersion
            || draft.EncounterVersion != request.ExpectedEncounterVersion
            || run.State != "Succeeded"
            || draft.ReviewStatus is "Rejected" or "Invalidated")
            return await InvalidateDraftAsync(draft, actor, "assistance_source_stale", cancellationToken);

        var sourceRevision = await db.EncounterRevisions.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == draft.SourceRevisionId && x.EncounterId == draft.EncounterId, cancellationToken);
        if (sourceRevision is null
            || !FixedEquals(
                AssistanceCanonicalSource.Sha256(AssistanceCanonicalSource.Build(
                    sourceRevision.Findings, sourceRevision.PatientInstructions)),
                draft.SourceTextHash))
            return await InvalidateDraftAsync(draft, actor, "assistance_source_stale", cancellationToken);

        var proposal = JsonSerializer.Deserialize<Dictionary<string, string>>(draft.AllowedFieldsJson, Json)
            ?? new Dictionary<string, string>(StringComparer.Ordinal);
        var allowlist = requiredTaskType == "LiteralCapture" ? LiteralFields : NoteFields;
        if (selected.Any(field => !allowlist.Contains(field)))
            return Failure(400, "field_not_allowed");
        if (selected.Any(field => !proposal.ContainsKey(field)))
            return Failure(400, "field_not_available");

        var profileFields = selected.Where(field => !IsMedicationField(field))
            .Select(field => new AssistanceFieldCopy(field, proposal[field]))
            .ToArray();
        if (profileFields.Length != selected.Length)
            return Failure(409, "medication_transfer_not_supported");
        if (profileFields.Length == 0)
            return Failure(400, "fields_required");

        var applied = await encounterWorkflow.ApplyAssistanceFieldsAsync(
            user,
            draft.EncounterId,
            new ApplyAssistanceFieldsRequest(
                request.ExpectedEncounterVersion,
                draft.SourceRevisionId,
                draft.SourceTextHash,
                profileFields),
            correlationId,
            cancellationToken);
        if (applied.ErrorCode is not null)
        {
            if (applied.ErrorCode is "encounter_version_stale" or "assistance_source_stale")
                return await InvalidateDraftAsync(draft, actor, applied.ErrorCode, cancellationToken);
            return Failure(applied.StatusCode, applied.ErrorCode);
        }

        draft.ReviewStatus = "PartiallyTransferred";
        draft.ReviewedByDentistId = actor.Dentist.Id;
        draft.ReviewedAtUtc = DateTimeOffset.UtcNow;
        var audit = NewAudit(draft.ClinicId, draft.EncounterId, run.Id, draft.Id,
            actor.PrincipalId, profile.Id, "FieldTransferred", "Transferred", "clinician_selected");
        db.AssistanceAuditEvents.Add(audit);
        await db.SaveChangesAsync(cancellationToken);
        draft.TransferAuditRef = audit.Id;
        await db.SaveChangesAsync(cancellationToken);
        return new AssistanceOperationResult(200, null, new { draft.Id, draft.ReviewStatus });
    }

    private async Task<(AssistanceActor? Actor, int StatusCode, string? ErrorCode)> AuthorizeEncounterAsync(
        ClaimsPrincipal user,
        Encounter encounter,
        string correlationId,
        CancellationToken cancellationToken,
        string auditAction = "UnauthorizedAttempt")
    {
        var scope = await scopeAuthorization.ResolveAsync(user, cancellationToken);
        if (!scope.IsAuthenticated || scope.Principal is null)
        {
            await WriteAuditAsync(encounter.ClinicId, encounter.Id, null, null, null, null,
                auditAction, "Denied", "unauthorized", cancellationToken);
            return (null, 401, "unauthorized");
        }
        if (!scope.Memberships.Any(x => x.ClinicId == encounter.ClinicId && x.Capability == nameof(ClinicCapability.Dentist)))
        {
            await WriteAuditAsync(encounter.ClinicId, encounter.Id, null, null, scope.Principal.Id, null,
                auditAction, "Denied", "dentist_capability_required", cancellationToken);
            return (null, 403, "forbidden");
        }
        var dentist = await db.DentistProfiles.AsNoTracking().FirstOrDefaultAsync(
            x => x.ClinicId == encounter.ClinicId && x.PrincipalId == scope.Principal.Id && x.IsActive,
            cancellationToken);
        if (dentist is null)
        {
            await WriteAuditAsync(encounter.ClinicId, encounter.Id, null, null, scope.Principal.Id, null,
                auditAction, "Denied", "dentist_profile_inactive", cancellationToken);
            return (null, 403, "forbidden");
        }
        if (dentist.Id != encounter.OwningDentistId)
        {
            await WriteAuditAsync(encounter.ClinicId, encounter.Id, null, null, scope.Principal.Id, null,
                auditAction, "Denied", "encounter_owner_mismatch", cancellationToken);
            return (null, 404, "not_found");
        }
        var careGrantActive = await db.ClinicPatientCareGrants.AsNoTracking().AnyAsync(grant =>
            grant.Id == encounter.CareGrantId
            && grant.ClinicId == encounter.ClinicId
            && grant.PatientRegistrationId == encounter.PatientRegistrationId
            && grant.DentistProfileId == dentist.Id
            && grant.Status == CareGrantStatus.Active
            && grant.RevokedAtUtc == null
            && grant.Purpose == "direct_care",
            cancellationToken);
        if (!careGrantActive)
        {
            await WriteAuditAsync(encounter.ClinicId, encounter.Id, null, null, scope.Principal.Id, null,
                auditAction, "Denied", "care_grant_inactive", cancellationToken);
            return (null, 403, "forbidden");
        }
        return (new AssistanceActor(scope.Principal.Id, dentist), 200, null);
    }

    private async Task<(AssistanceActor? Actor, int StatusCode, string? ErrorCode)> AuthorizeClinicDentistAsync(
        ClaimsPrincipal user,
        int clinicId,
        string correlationId,
        CancellationToken cancellationToken)
    {
        if (!await db.Clinics.AsNoTracking().AnyAsync(x => x.Id == clinicId, cancellationToken))
            return (null, 404, "not_found");

        var scope = await scopeAuthorization.ResolveAsync(user, cancellationToken);
        if (!scope.IsAuthenticated || scope.Principal is null)
        {
            await WriteAuditAsync(clinicId, null, null, null, null, null,
                "UnauthorizedAttempt", "Denied", "unauthorized", cancellationToken);
            return (null, 401, "unauthorized");
        }
        if (!scope.Memberships.Any(x => x.ClinicId == clinicId && x.Capability == nameof(ClinicCapability.Dentist)))
        {
            await WriteAuditAsync(clinicId, null, null, null, scope.Principal.Id, null,
                "UnauthorizedAttempt", "Denied", "dentist_capability_required", cancellationToken);
            return (null, 403, "forbidden");
        }
        var dentist = await db.DentistProfiles.AsNoTracking().FirstOrDefaultAsync(
            x => x.ClinicId == clinicId && x.PrincipalId == scope.Principal.Id && x.IsActive,
            cancellationToken);
        if (dentist is null)
        {
            await WriteAuditAsync(clinicId, null, null, null, scope.Principal.Id, null,
                "UnauthorizedAttempt", "Denied", "dentist_profile_inactive", cancellationToken);
            return (null, 403, "forbidden");
        }
        return (new AssistanceActor(scope.Principal.Id, dentist), 200, null);
    }

    private async Task<AssistanceOperationResult> InvalidateDraftAsync(
        AssistanceDraft draft,
        AssistanceActor actor,
        string reasonCode,
        CancellationToken cancellationToken)
    {
        draft.ReviewStatus = "Invalidated";
        var run = await db.AssistanceRuns.FirstAsync(x => x.Id == draft.RunId, cancellationToken);
        run.State = "Invalidated";
        run.RedactedErrorCode = reasonCode;
        db.AssistanceAuditEvents.Add(NewAudit(draft.ClinicId, draft.EncounterId, run.Id, draft.Id,
            actor.PrincipalId, run.ProfileId, "DraftInvalidated", "Invalidated", reasonCode));
        await db.SaveChangesAsync(cancellationToken);
        return Failure(409, reasonCode);
    }

    private static void ProcessClericalResponse(
        ClericalWordingProviderResponse response,
        string sourceText,
        IReadOnlyList<AssistanceSourceField> sourceFields,
        int maxOutputChars,
        string sourceLocale,
        IDictionary<string, string> fields,
        ICollection<object> sourceRefs,
        ICollection<object> ambiguities,
        AssistanceRun run)
    {
        run.AbstentionCount = Math.Max(0, response.AbstentionCount);
        if (response.Disposition == "BudgetExhausted")
        {
            run.State = "BudgetExhausted";
            run.RedactedErrorCode = SafeErrorCode(response.ErrorCode ?? "provider_budget_exhausted");
            return;
        }
        if (response.SchemaVersion != 1)
        {
            AddAmbiguity(ambiguities, "schema_invalid");
            run.AbstentionCount++;
            return;
        }
        if (response.UnsupportedClaimFlags.Count > 0)
        {
            AddAmbiguity(ambiguities, "unsupported_claim");
            run.AbstentionCount++;
            return;
        }
        if (response.ProposedFields.Keys.Any(key => !NoteFields.Contains(key)))
        {
            AddAmbiguity(ambiguities, "field_not_allowed");
            run.AbstentionCount++;
            return;
        }
        if (response.ProposedFields.Values.Sum(value => (long)value.Length) > maxOutputChars)
        {
            AddAmbiguity(ambiguities, "output_budget_exceeded");
            run.AbstentionCount++;
            return;
        }

        var citations = response.Citations;
        var validation = BilingualSpanValidator.ValidateAndCopy(
            sourceText,
            citations.Select(span => new LiteralSpanCandidate(
                span.FieldKey, span.StartCodePoint, span.EndCodePoint, span.IsAmbiguous, span.AmbiguityReason)).ToArray(),
            NoteFields);
        foreach (var rejected in validation.Rejected)
            ambiguities.Add(new { fieldKey = rejected.FieldKey, reasonCode = rejected.ReasonCode });

        foreach (var proposal in response.ProposedFields)
        {
            var copied = validation.Accepted.FirstOrDefault(span => span.FieldKey == proposal.Key);
            var sourceField = sourceFields.FirstOrDefault(field => field.FieldKey == proposal.Key);
            var citation = citations.FirstOrDefault(span => span.FieldKey == proposal.Key);
            if (copied is null || sourceField is null
                || !string.Equals(copied.CopiedVerbatimText, sourceField.Text, StringComparison.Ordinal)
                || !string.Equals(proposal.Value, copied.CopiedVerbatimText, StringComparison.Ordinal)
                || !HasLocaleConsistentText(proposal.Value, sourceLocale)
                || OutOfScopePattern.IsMatch(proposal.Value)
                || citation is null
                || (citation.ProviderText is not null
                    && !string.Equals(citation.ProviderText, copied.CopiedVerbatimText, StringComparison.Ordinal))
                || !NumericLabelsEqual(proposal.Value, sourceField.Text))
            {
                ambiguities.Add(new { fieldKey = proposal.Key, reasonCode = "unverified_proposal" });
                run.AbstentionCount++;
                continue;
            }
            fields[proposal.Key] = copied.CopiedVerbatimText;
            sourceRefs.Add(new
            {
                fieldKey = proposal.Key,
                sourceRevisionId = run.SourceRevisionId,
                sourceTextHash = run.SourceTextHash,
                startCodePoint = copied.StartCodePoint,
                endCodePoint = copied.EndCodePoint,
                copiedVerbatimText = copied.CopiedVerbatimText
            });
        }
    }

    private static void ProcessLiteralResponse(
        LiteralCaptureProviderResponse response,
        string sourceText,
        IReadOnlyList<AssistanceSourceField> sourceFields,
        int maxOutputChars,
        string sourceLocale,
        IDictionary<string, string> fields,
        ICollection<object> sourceRefs,
        ICollection<object> ambiguities,
        AssistanceRun run)
    {
        run.AbstentionCount = Math.Max(0, response.AbstentionCount);
        if (response.Disposition == "BudgetExhausted")
        {
            run.State = "BudgetExhausted";
            run.RedactedErrorCode = SafeErrorCode(response.ErrorCode ?? "provider_budget_exhausted");
            return;
        }
        if (response.SchemaVersion != 1)
        {
            AddAmbiguity(ambiguities, "schema_invalid");
            run.AbstentionCount++;
            return;
        }

        var validation = BilingualSpanValidator.ValidateAndCopy(
            sourceText,
            response.Candidates.Select(candidate => new LiteralSpanCandidate(
                candidate.FieldKey, candidate.StartCodePoint, candidate.EndCodePoint,
                candidate.IsAmbiguous, candidate.AmbiguityReason)).ToArray(),
            LiteralFields);
        foreach (var rejected in validation.Rejected)
            ambiguities.Add(new { fieldKey = rejected.FieldKey, reasonCode = rejected.ReasonCode });

        if (validation.Accepted.Sum(span => (long)span.CopiedVerbatimText.Length) > maxOutputChars)
        {
            AddAmbiguity(ambiguities, "output_budget_exceeded");
            run.AbstentionCount++;
            return;
        }

        foreach (var candidate in response.Candidates)
        {
            var copied = validation.Accepted.FirstOrDefault(span =>
                span.FieldKey == candidate.FieldKey
                && span.StartCodePoint == candidate.StartCodePoint
                && span.EndCodePoint == candidate.EndCodePoint);
            if (copied is null)
                continue;
            if (IsMedicationField(candidate.FieldKey))
            {
                ambiguities.Add(new { fieldKey = candidate.FieldKey, reasonCode = "medication_field_transfer_disabled" });
                continue;
            }
            if (copied.CopiedVerbatimText.Length > maxOutputChars
                || (candidate.ProviderText is not null
                    && !string.Equals(candidate.ProviderText, copied.CopiedVerbatimText, StringComparison.Ordinal)))
            {
                ambiguities.Add(new { fieldKey = candidate.FieldKey, reasonCode = "unverified_span_text" });
                run.AbstentionCount++;
                continue;
            }
            var sourceField = sourceFields.FirstOrDefault(field =>
                field.FieldKey == candidate.FieldKey
                && field.StartCodePoint == copied.StartCodePoint
                && field.EndCodePoint == copied.EndCodePoint);
            if (sourceField is null
                || !string.Equals(sourceField.Text, copied.CopiedVerbatimText, StringComparison.Ordinal)
                || !HasLocaleConsistentText(copied.CopiedVerbatimText, sourceLocale)
                || OutOfScopePattern.IsMatch(copied.CopiedVerbatimText))
            {
                ambiguities.Add(new { fieldKey = candidate.FieldKey, reasonCode = "span_not_source_field" });
                run.AbstentionCount++;
                continue;
            }
            fields[candidate.FieldKey] = copied.CopiedVerbatimText;
            sourceRefs.Add(new
            {
                fieldKey = candidate.FieldKey,
                sourceRevisionId = run.SourceRevisionId,
                sourceTextHash = run.SourceTextHash,
                startCodePoint = copied.StartCodePoint,
                endCodePoint = copied.EndCodePoint,
                copiedVerbatimText = copied.CopiedVerbatimText
            });
        }
    }

    private async Task WriteAuditAsync(
        int clinicId,
        Guid? encounterId,
        Guid? runId,
        Guid? draftId,
        Guid? actorId,
        Guid? profileId,
        string action,
        string disposition,
        string outcomeCode,
        CancellationToken cancellationToken)
    {
        var profile = profileId.HasValue
            ? await db.AssistanceProfiles.AsNoTracking().FirstOrDefaultAsync(x => x.Id == profileId.Value, cancellationToken)
            : null;
        db.AssistanceAuditEvents.Add(NewAudit(clinicId, encounterId, runId, draftId, actorId,
            profile?.Id, action, disposition, outcomeCode, profile, null));
        await db.SaveChangesAsync(cancellationToken);
    }

    private static AssistanceAuditEvent NewAudit(
        int clinicId,
        Guid? encounterId,
        Guid? runId,
        Guid? draftId,
        Guid? actorId,
        Guid? profileId,
        string action,
        string disposition,
        string outcomeCode,
        AssistanceProfile? profile = null,
        int? latencyMs = null)
        => new()
        {
            ClinicId = clinicId,
            EncounterId = encounterId,
            RunId = runId,
            DraftId = draftId,
            ActorPrincipalId = actorId,
            ProfileId = profileId,
            Action = action,
            Provider = profile?.Provider,
            Model = profile?.Model,
            ConfigurationVersion = profile?.Version,
            LatencyMs = latencyMs,
            Disposition = disposition,
            OutcomeCode = outcomeCode,
            OccurredAtUtc = DateTimeOffset.UtcNow
        };

    private static AssistanceRunDto ToRunDto(AssistanceRun run, AssistanceDraft draft)
    {
        var fields = JsonSerializer.Deserialize<Dictionary<string, string>>(draft.AllowedFieldsJson, Json)
            ?? new Dictionary<string, string>(StringComparer.Ordinal);
        var refs = JsonSerializer.Deserialize<JsonElement>(draft.SourceRefsJson, Json);
        var ambiguities = JsonSerializer.Deserialize<JsonElement>(draft.AmbiguitiesJson, Json);
        return new AssistanceRunDto(
            run.Id,
            run.EncounterId,
            run.SourceRevisionId,
            run.SourceRevisionNumber,
            run.EncounterVersion,
            run.SourceTextHash,
            run.SourceLocale,
            run.TaskType,
            run.Provider,
            run.Model,
            run.PolicyVersion,
            run.State,
            run.LatencyMs,
            run.RedactedErrorCode,
            run.OutOfScopeAttemptCount,
            run.AbstentionCount,
            new AssistanceDraftDto(
                draft.Id, draft.RunId, draft.TaskType, fields, refs, ambiguities, draft.ReviewStatus, draft.CreatedAtUtc),
            run.CreatedAtUtc);
    }

    private static void AddAmbiguity(ICollection<object> ambiguities, string reasonCode)
        => ambiguities.Add(new { reasonCode });

    private static string SafeErrorCode(string code)
        => SafeErrorCodes.TryGetValue(code, out var safeCode) ? safeCode : "provider_failure";

    private static bool HasLocaleConsistentText(string value, string locale)
    {
        var hasMalayalam = value.Any(character => character is >= '\u0D00' and <= '\u0D7F');
        var hasLatin = value.Any(character => character is >= 'A' and <= 'Z' or >= 'a' and <= 'z');
        return locale switch
        {
            "en" => !hasMalayalam,
            "ml" => hasMalayalam && !hasLatin,
            "en-ml" => true,
            _ => false
        };
    }

    private static bool NumericLabelsEqual(string proposed, string source)
        => string.Join("", Regex.Matches(proposed, @"\p{N}+").Select(match => match.Value))
            == string.Join("", Regex.Matches(source, @"\p{N}+").Select(match => match.Value));

    private static bool IsMedicationField(string field)
        => field.StartsWith("Medication", StringComparison.Ordinal);

    private static bool FixedEquals(string left, string right)
    {
        if (left.Length != right.Length)
            return false;
        return CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(left), Encoding.ASCII.GetBytes(right));
    }

    private static AssistanceOperationResult Failure(int statusCode, string errorCode)
        => new(statusCode, errorCode, null);

    private sealed record AssistanceActor(Guid PrincipalId, DentistProfile Dentist);
}
