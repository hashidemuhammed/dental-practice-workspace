using System.Data;
using System.Globalization;
using System.Security.Claims;
using DentalPractice.Application;
using DentalPractice.Domain;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace DentalPractice.Infrastructure;

public sealed class SqlClinicalChartService(
    DentalPracticeDbContext dbContext,
    IScopeAuthorizationService scopeAuth,
    IAuditWriter auditWriter) : IClinicalChartService
{
    private static readonly IReadOnlyList<string> ChartDisclaimers =
    [
        "Synthetic-only demo environment with fictional patient and clinical fixtures.",
        "Informational provenance record only: no automated diagnosis, risk scoring, or medication safety assurance."
    ];

    public async Task<ClinicalOperationResult> CreateCareGrantAsync(
        ClaimsPrincipal user,
        int clinicId,
        CreateCareGrantRequest request,
        string correlationId,
        CancellationToken cancellationToken)
    {
        var auth = await scopeAuth.AuthorizeClinicStaffAsync(
            user,
            clinicId,
            [ClinicCapability.ClinicAdmin],
            "CareGrantCreate",
            "ClinicPatientCareGrant",
            request.PatientRegistrationId.ToString(),
            correlationId,
            cancellationToken);

        if (!auth.IsAuthorized || auth.PrincipalId is null)
            return ErrorResult(auth.StatusCode, "forbidden");

        var purpose = string.IsNullOrWhiteSpace(request.Purpose) ? "direct_care" : request.Purpose.Trim();
        if (!string.Equals(purpose, "direct_care", StringComparison.Ordinal))
            return ErrorResult(403, "invalid_purpose");

        var registration = await dbContext.PatientRegistrations
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.Id == request.PatientRegistrationId && r.ClinicId == clinicId, cancellationToken);
        if (registration is null)
            return ErrorResult(404, "not_found");

        var dentist = await dbContext.DentistProfiles
            .AsNoTracking()
            .FirstOrDefaultAsync(d => d.Id == request.DentistProfileId && d.ClinicId == clinicId && d.IsActive, cancellationToken);
        if (dentist is null)
            return ErrorResult(404, "not_found");

        var utcNow = DateTimeOffset.UtcNow;
        var hasDentistMembership = await dbContext.Memberships
            .AsNoTracking()
            .AnyAsync(m => m.ClinicId == clinicId
                && m.PrincipalId == dentist.PrincipalId
                && m.Capability == ClinicCapability.Dentist
                && m.RevokedAtUtc == null
                && m.ValidFromUtc <= utcNow
                && (m.ValidUntilUtc == null || m.ValidUntilUtc >= utcNow), cancellationToken);
        if (!hasDentistMembership)
            return ErrorResult(409, "dentist_membership_inactive");

        var duplicateActive = await dbContext.ClinicPatientCareGrants
            .AsNoTracking()
            .AnyAsync(g => g.ClinicId == clinicId
                && g.PatientRegistrationId == request.PatientRegistrationId
                && g.DentistProfileId == request.DentistProfileId
                && g.Status == CareGrantStatus.Active
                && g.RevokedAtUtc == null, cancellationToken);
        if (duplicateActive)
            return ErrorResult(409, "care_grant_already_active");

        var grant = new ClinicPatientCareGrant
        {
            Id = Guid.NewGuid(),
            ClinicId = clinicId,
            PatientRegistrationId = request.PatientRegistrationId,
            DentistProfileId = request.DentistProfileId,
            Status = CareGrantStatus.Active,
            Purpose = purpose,
            GrantedByPrincipalId = auth.PrincipalId.Value,
            GrantedAtUtc = utcNow,
            Version = 1
        };

        dbContext.ClinicPatientCareGrants.Add(grant);
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            return ErrorResult(409, "care_grant_already_active");
        }

        await auditWriter.WriteAsync(new AuditEntry(
            clinicId,
            auth.PrincipalId.Value,
            "CareGrantCreated",
            "ClinicPatientCareGrant",
            grant.Id.ToString(),
            "Success",
            $"Granted care scope for chartRef={registration.ChartRef} purpose={purpose}",
            correlationId), cancellationToken);

        return new ClinicalOperationResult(201, null, new CareGrantDto(
            grant.Id,
            grant.ClinicId,
            grant.PatientRegistrationId,
            registration.ChartRef,
            grant.DentistProfileId,
            grant.Status.ToString(),
            grant.Purpose,
            grant.GrantedAtUtc,
            grant.RevokedAtUtc,
            grant.Version));
    }

    public async Task<ClinicalOperationResult> RevokeCareGrantAsync(
        ClaimsPrincipal user,
        int clinicId,
        Guid grantId,
        string correlationId,
        CancellationToken cancellationToken)
    {
        var auth = await scopeAuth.AuthorizeClinicStaffAsync(
            user,
            clinicId,
            [ClinicCapability.ClinicAdmin],
            "CareGrantRevoke",
            "ClinicPatientCareGrant",
            grantId.ToString(),
            correlationId,
            cancellationToken);

        if (!auth.IsAuthorized || auth.PrincipalId is null)
            return ErrorResult(auth.StatusCode, "forbidden");

        var grant = await dbContext.ClinicPatientCareGrants
            .Include(g => g.PatientRegistration)
            .FirstOrDefaultAsync(g => g.Id == grantId && g.ClinicId == clinicId, cancellationToken);
        if (grant is null)
            return ErrorResult(404, "not_found");

        if (grant.Status == CareGrantStatus.Revoked)
            return ErrorResult(409, "care_grant_already_revoked");

        var utcNow = DateTimeOffset.UtcNow;
        grant.Status = CareGrantStatus.Revoked;
        grant.RevokedByPrincipalId = auth.PrincipalId.Value;
        grant.RevokedAtUtc = utcNow;
        grant.Version += 1;

        await dbContext.SaveChangesAsync(cancellationToken);

        await auditWriter.WriteAsync(new AuditEntry(
            clinicId,
            auth.PrincipalId.Value,
            "CareGrantRevoked",
            "ClinicPatientCareGrant",
            grant.Id.ToString(),
            "Success",
            $"Revoked care scope for chartRef={grant.PatientRegistration?.ChartRef ?? grant.PatientRegistrationId.ToString()} version={grant.Version}",
            correlationId), cancellationToken);

        return new ClinicalOperationResult(200, null, new CareGrantDto(
            grant.Id,
            grant.ClinicId,
            grant.PatientRegistrationId,
            grant.PatientRegistration?.ChartRef ?? string.Empty,
            grant.DentistProfileId,
            grant.Status.ToString(),
            grant.Purpose,
            grant.GrantedAtUtc,
            grant.RevokedAtUtc,
            grant.Version));
    }

    public async Task<ClinicalOperationResult> ListCareGrantsAsync(
        ClaimsPrincipal user,
        int clinicId,
        string correlationId,
        CancellationToken cancellationToken)
    {
        var auth = await scopeAuth.AuthorizeClinicStaffAsync(
            user,
            clinicId,
            [ClinicCapability.ClinicAdmin, ClinicCapability.Dentist],
            "CareGrantList",
            "ClinicPatientCareGrant",
            clinicId.ToString(CultureInfo.InvariantCulture),
            correlationId,
            cancellationToken);

        if (!auth.IsAuthorized || auth.PrincipalId is null)
            return ErrorResult(auth.StatusCode, "forbidden");

        var isClinicAdmin = auth.ClinicMemberships.Any(m => m.ClinicId == clinicId && m.Capability == nameof(ClinicCapability.ClinicAdmin));
        var query = dbContext.ClinicPatientCareGrants
            .AsNoTracking()
            .Where(g => g.ClinicId == clinicId);

        if (!isClinicAdmin)
        {
            var dentistProfile = await dbContext.DentistProfiles
                .AsNoTracking()
                .FirstOrDefaultAsync(d => d.ClinicId == clinicId && d.PrincipalId == auth.PrincipalId.Value && d.IsActive, cancellationToken);
            if (dentistProfile is null)
                return new ClinicalOperationResult(200, null, Array.Empty<CareGrantDto>());

            query = query.Where(g => g.DentistProfileId == dentistProfile.Id && g.Status == CareGrantStatus.Active && g.RevokedAtUtc == null);
        }

        var grants = await query
            .OrderByDescending(g => g.GrantedAtUtc)
            .Select(g => new CareGrantDto(
                g.Id,
                g.ClinicId,
                g.PatientRegistrationId,
                g.PatientRegistration!.ChartRef,
                g.DentistProfileId,
                g.Status.ToString(),
                g.Purpose,
                g.GrantedAtUtc,
                g.RevokedAtUtc,
                g.Version))
            .ToListAsync(cancellationToken);

        return new ClinicalOperationResult(200, null, grants);
    }

    public async Task<ClinicalOperationResult> RegisterClinicPatientAsync(
        ClaimsPrincipal user,
        RegisterClinicPatientRequest request,
        string? purpose,
        string correlationId,
        CancellationToken cancellationToken)
    {
        var auth = await scopeAuth.AuthorizeClinicStaffAsync(
            user,
            request.ClinicId,
            [ClinicCapability.Receptionist],
            "ClinicPatientRegister",
            "PatientRegistration",
            request.ChartRef,
            correlationId,
            cancellationToken);

        if (!auth.IsAuthorized || auth.PrincipalId is null)
            return ErrorResult(auth.StatusCode, "forbidden");

        var effectivePurpose = NormalizePurpose(purpose ?? request.Purpose, "operational_registration");
        if (!string.Equals(effectivePurpose, "operational_registration", StringComparison.Ordinal))
        {
            await WriteRedactedAuditAsync(request.ClinicId, auth.PrincipalId.Value, "ClinicPatientRegister", "PatientRegistration", "new", "Denied", $"Invalid purpose={effectivePurpose}", correlationId, cancellationToken);
            return ErrorResult(403, "invalid_purpose");
        }

        var chartRef = request.ChartRef?.Trim() ?? string.Empty;
        var fullName = request.FullName?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(chartRef) || chartRef.Length > 64 || string.IsNullOrWhiteSpace(fullName) || fullName.Length > 200)
            return ErrorResult(400, "invalid_patient_registration");

        if (request.PatientIdentityId.HasValue)
        {
            var identityExists = await dbContext.PatientIdentities
                .AsNoTracking()
                .AnyAsync(p => p.Id == request.PatientIdentityId.Value, cancellationToken);
            if (!identityExists)
                return ErrorResult(404, "not_found");

            var hasClinicGrant = await dbContext.ClinicPatientGrants
                .AsNoTracking()
                .AnyAsync(g => g.ClinicId == request.ClinicId
                    && g.PatientIdentityId == request.PatientIdentityId.Value
                    && g.Status == ClinicPatientGrantStatus.Active
                    && g.RevokedAtUtc == null, cancellationToken);
            if (!hasClinicGrant)
                return ErrorResult(403, "patient_clinic_grant_required");
        }

        var duplicateChartRef = await dbContext.PatientRegistrations
            .AsNoTracking()
            .AnyAsync(r => r.ClinicId == request.ClinicId && r.ChartRef == chartRef, cancellationToken);
        if (duplicateChartRef)
            return ErrorResult(409, "duplicate_chart_ref");

        if (request.PatientIdentityId.HasValue)
        {
            var duplicateIdentity = await dbContext.PatientRegistrations
                .AsNoTracking()
                .AnyAsync(r => r.ClinicId == request.ClinicId && r.PatientIdentityId == request.PatientIdentityId.Value, cancellationToken);
            if (duplicateIdentity)
                return ErrorResult(409, "patient_already_registered");
        }

        var utcNow = DateTimeOffset.UtcNow;
        var registration = new PatientRegistration
        {
            Id = Guid.NewGuid(),
            ClinicId = request.ClinicId,
            PatientIdentityId = request.PatientIdentityId,
            ChartRef = chartRef,
            FullName = fullName,
            DateOfBirth = request.DateOfBirth,
            OperationalPhone = string.IsNullOrWhiteSpace(request.OperationalPhone) ? null : request.OperationalPhone.Trim(),
            RegisteredByPrincipalId = auth.PrincipalId.Value,
            AllergyStatus = AllergyStatus.Unknown,
            AllergyStatusSource = AllergyStatusSource.None,
            AllergyStatusVerificationState = AllergyStatusVerificationState.NotAssessed,
            Version = 1,
            CreatedAtUtc = utcNow,
            UpdatedAtUtc = utcNow
        };

        dbContext.PatientRegistrations.Add(registration);
        await dbContext.SaveChangesAsync(cancellationToken);

        await WriteRedactedAuditAsync(
            registration.ClinicId,
            auth.PrincipalId.Value,
            "ClinicPatientRegistered",
            "PatientRegistration",
            registration.Id.ToString(),
            "Success",
            $"Registered chartRef={registration.ChartRef} purpose={effectivePurpose}",
            correlationId,
            cancellationToken);

        return new ClinicalOperationResult(201, null, ToDemographicsDto(registration));
    }

    public async Task<ClinicalOperationResult> ListClinicPatientsAsync(
        ClaimsPrincipal user,
        int clinicId,
        string correlationId,
        CancellationToken cancellationToken)
    {
        var auth = await scopeAuth.AuthorizeClinicStaffAsync(
            user,
            clinicId,
            [ClinicCapability.Receptionist, ClinicCapability.Dentist],
            "ClinicPatientList",
            "PatientRegistration",
            clinicId.ToString(CultureInfo.InvariantCulture),
            correlationId,
            cancellationToken);

        if (!auth.IsAuthorized || auth.PrincipalId is null)
            return ErrorResult(auth.StatusCode, "forbidden");

        var isReceptionist = auth.ClinicMemberships.Any(m => m.ClinicId == clinicId && m.Capability == nameof(ClinicCapability.Receptionist));
        var query = dbContext.PatientRegistrations
            .AsNoTracking()
            .Where(r => r.ClinicId == clinicId);

        if (!isReceptionist)
        {
            var dentistProfile = await dbContext.DentistProfiles
                .AsNoTracking()
                .FirstOrDefaultAsync(d => d.ClinicId == clinicId && d.PrincipalId == auth.PrincipalId.Value && d.IsActive, cancellationToken);
            if (dentistProfile is null)
                return new ClinicalOperationResult(200, null, Array.Empty<PatientDemographicsDto>());

            var grantedIds = dbContext.ClinicPatientCareGrants
                .AsNoTracking()
                .Where(g => g.ClinicId == clinicId
                    && g.DentistProfileId == dentistProfile.Id
                    && g.Status == CareGrantStatus.Active
                    && g.RevokedAtUtc == null)
                .Select(g => g.PatientRegistrationId);

            query = query.Where(r => grantedIds.Contains(r.Id));
        }

        var rows = await query
            .OrderBy(r => r.ChartRef)
            .Select(r => new PatientDemographicsDto(
                r.Id,
                r.ClinicId,
                r.PatientIdentityId,
                r.ChartRef,
                r.FullName,
                r.DateOfBirth,
                r.OperationalPhone,
                r.Version,
                r.CreatedAtUtc))
            .ToListAsync(cancellationToken);

        return new ClinicalOperationResult(200, null, rows);
    }

    public async Task<ClinicalOperationResult> GetPatientDemographicsAsync(
        ClaimsPrincipal user,
        Guid patientRegistrationId,
        string? purpose,
        string correlationId,
        CancellationToken cancellationToken)
    {
        var scope = await scopeAuth.ResolveAsync(user, cancellationToken);
        if (!scope.IsAuthenticated || scope.Principal is null)
            return ErrorResult(401, "unauthorized");

        var registration = await dbContext.PatientRegistrations
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.Id == patientRegistrationId, cancellationToken);

        if (registration is null)
            return ErrorResult(404, "not_found");

        var isReceptionist = HasActiveCapability(scope, registration.ClinicId, ClinicCapability.Receptionist);
        var isDentist = HasActiveCapability(scope, registration.ClinicId, ClinicCapability.Dentist);

        if (isReceptionist)
        {
            var effectivePurpose = NormalizePurpose(purpose, "operational_lookup");
            if (!string.Equals(effectivePurpose, "operational_lookup", StringComparison.Ordinal))
            {
                await WriteRedactedAuditAsync(registration.ClinicId, scope.Principal.Id, "DemographicsReadDenied", "PatientRegistration", registration.Id.ToString(), "Denied", $"Invalid purpose={effectivePurpose}", correlationId, cancellationToken);
                return ErrorResult(403, "invalid_purpose");
            }

            return new ClinicalOperationResult(200, null, ToDemographicsDto(registration));
        }

        if (isDentist)
        {
            var hasCareGrant = await HasActiveCareGrantAsync(registration.ClinicId, registration.Id, scope.Principal.Id, cancellationToken);
            if (!hasCareGrant)
            {
                await WriteRedactedAuditAsync(registration.ClinicId, scope.Principal.Id, "DemographicsReadDenied", "PatientRegistration", registration.Id.ToString(), "Denied", "Missing or revoked care grant", correlationId, cancellationToken);
                return ErrorResult(404, "not_found");
            }

            var effectivePurpose = NormalizePurpose(purpose, "direct_care");
            if (!string.Equals(effectivePurpose, "direct_care", StringComparison.Ordinal))
            {
                await WriteRedactedAuditAsync(registration.ClinicId, scope.Principal.Id, "DemographicsReadDenied", "PatientRegistration", registration.Id.ToString(), "Denied", $"Invalid purpose={effectivePurpose}", correlationId, cancellationToken);
                return ErrorResult(403, "invalid_purpose");
            }

            return new ClinicalOperationResult(200, null, ToDemographicsDto(registration));
        }

        var isSameClinicRestrictedStaff =
            HasActiveCapability(scope, registration.ClinicId, ClinicCapability.ClinicAdmin)
            || scope.Memberships.Any(m => m.Capability == nameof(ClinicCapability.PlatformReviewer));

        await WriteRedactedAuditAsync(
            isSameClinicRestrictedStaff ? registration.ClinicId : null,
            scope.Principal.Id,
            "DemographicsReadDenied",
            "PatientRegistration",
            registration.Id.ToString(),
            "Denied",
            "Unauthorized role or clinic scope",
            correlationId,
            cancellationToken);

        return ErrorResult(isSameClinicRestrictedStaff ? 403 : 404, isSameClinicRestrictedStaff ? "forbidden" : "not_found");
    }

    public async Task<ClinicalOperationResult> GetPatientChartAsync(
        ClaimsPrincipal user,
        Guid patientRegistrationId,
        string? purpose,
        string correlationId,
        CancellationToken cancellationToken)
    {
        var auth = await AuthorizeClinicalReadOrWriteAsync(user, patientRegistrationId, purpose, "chart.access_denied", correlationId, cancellationToken);
        if (auth.Error is not null || auth.Registration is null || auth.PrincipalId is null)
            return auth.Error ?? ErrorResult(403, "forbidden");

        var registration = auth.Registration;
        var allHistories = await dbContext.HistoryEntries
            .AsNoTracking()
            .Where(h => h.PatientRegistrationId == registration.Id)
            .OrderByDescending(h => h.RecordedAtUtc)
            .ThenByDescending(h => h.Id)
            .ToListAsync(cancellationToken);

        var supersededHistoryIds = allHistories
            .Where(h => h.SupersedesEntryId.HasValue)
            .Select(h => h.SupersedesEntryId!.Value)
            .ToHashSet();

        var activeHistories = allHistories
            .Where(h => !supersededHistoryIds.Contains(h.Id))
            .Select(ToHistoryDto)
            .ToList();

        var allAllergies = await dbContext.AllergyRecords
            .AsNoTracking()
            .Where(a => a.PatientRegistrationId == registration.Id)
            .OrderByDescending(a => a.RecordedAtUtc)
            .ThenByDescending(a => a.Id)
            .ToListAsync(cancellationToken);

        var supersededAllergyIds = allAllergies
            .Where(a => a.SupersedesAllergyRecordId.HasValue)
            .Select(a => a.SupersedesAllergyRecordId!.Value)
            .ToHashSet();

        var activeAllergies = allAllergies
            .Where(a => !supersededAllergyIds.Contains(a.Id))
            .Select(ToAllergyDto)
            .ToList();

        await WriteRedactedAuditAsync(
            registration.ClinicId,
            auth.PrincipalId.Value,
            "chart.accessed",
            "PatientRegistration",
            registration.Id.ToString(),
            "Success",
            $"Read chartRef={registration.ChartRef} version={registration.Version} purpose=direct_care",
            correlationId,
            cancellationToken);

        return new ClinicalOperationResult(200, null, new PatientChartDto(
            registration.Id,
            registration.ClinicId,
            registration.ChartRef,
            registration.FullName,
            registration.Version,
            new AllergyContextDto(
                registration.AllergyStatus.ToString(),
                registration.AllergyStatusSource.ToString(),
                registration.AllergyStatusVerificationState.ToString(),
                activeAllergies),
            activeHistories,
            ChartDisclaimers));
    }

    public async Task<ClinicalOperationResult> GetPatientChartHistoryAsync(
        ClaimsPrincipal user,
        Guid patientRegistrationId,
        string? purpose,
        string correlationId,
        CancellationToken cancellationToken)
    {
        var auth = await AuthorizeClinicalReadOrWriteAsync(user, patientRegistrationId, purpose, "chart.history_access_denied", correlationId, cancellationToken);
        if (auth.Error is not null || auth.Registration is null || auth.PrincipalId is null)
            return auth.Error ?? ErrorResult(403, "forbidden");

        var registration = auth.Registration;

        var histories = await dbContext.HistoryEntries
            .AsNoTracking()
            .Where(h => h.PatientRegistrationId == registration.Id)
            .OrderBy(h => h.RecordedAtUtc)
            .ThenBy(h => h.Id)
            .Select(h => ToHistoryDto(h))
            .ToListAsync(cancellationToken);

        var allergies = await dbContext.AllergyRecords
            .AsNoTracking()
            .Where(a => a.PatientRegistrationId == registration.Id)
            .OrderBy(a => a.RecordedAtUtc)
            .ThenBy(a => a.Id)
            .Select(a => ToAllergyDto(a))
            .ToListAsync(cancellationToken);

        var verificationEvents = await dbContext.VerificationEvents
            .AsNoTracking()
            .Where(v => v.PatientRegistrationId == registration.Id)
            .OrderBy(v => v.Id)
            .Select(v => new VerificationEventDto(
                v.Id,
                v.Action,
                v.HistoryEntryId,
                v.AllergyRecordId,
                v.SupersedesEntryId,
                v.VerificationState.ToString(),
                v.Source.ToString(),
                v.RegistrationVersion,
                v.ActorPrincipalId,
                v.ActorRole,
                v.VerificationNote,
                v.OccurredAtUtc))
            .ToListAsync(cancellationToken);

        await WriteRedactedAuditAsync(
            registration.ClinicId,
            auth.PrincipalId.Value,
            "chart.history_accessed",
            "PatientRegistration",
            registration.Id.ToString(),
            "Success",
            $"Read full history chartRef={registration.ChartRef} version={registration.Version} purpose=direct_care",
            correlationId,
            cancellationToken);

        return new ClinicalOperationResult(200, null, new PatientChartHistoryDto(
            registration.Id,
            registration.ClinicId,
            registration.ChartRef,
            registration.Version,
            new AllergyContextDto(
                registration.AllergyStatus.ToString(),
                registration.AllergyStatusSource.ToString(),
                registration.AllergyStatusVerificationState.ToString(),
                allergies),
            histories,
            allergies,
            verificationEvents,
            ChartDisclaimers));
    }

    public async Task<ClinicalOperationResult> SubmitPatientHistoryReportAsync(
        ClaimsPrincipal user,
        SubmitPatientHistoryReportRequest request,
        string? purpose,
        string correlationId,
        CancellationToken cancellationToken)
    {
        var scope = await scopeAuth.ResolveAsync(user, cancellationToken);
        if (!scope.IsAuthenticated || scope.Principal is null)
            return ErrorResult(401, "unauthorized");

        if (scope.PatientIdentity is null)
            return ErrorResult(403, "forbidden");

        var effectivePurpose = NormalizePurpose(purpose ?? request.Purpose, "patient_self_report");
        if (!string.Equals(effectivePurpose, "patient_self_report", StringComparison.Ordinal))
        {
            await WriteRedactedAuditAsync(null, scope.Principal.Id, "patient.history_report_denied", "PatientRegistration", request.PatientRegistrationId.ToString(), "Denied", $"Invalid purpose={effectivePurpose}", correlationId, cancellationToken);
            return ErrorResult(403, "invalid_purpose");
        }

        var registration = await dbContext.PatientRegistrations
            .FirstOrDefaultAsync(r => r.Id == request.PatientRegistrationId, cancellationToken);
        if (registration is null || registration.PatientIdentityId != scope.PatientIdentity.PatientIdentityId)
        {
            await WriteRedactedAuditAsync(null, scope.Principal.Id, "patient.history_report_denied", "PatientRegistration", request.PatientRegistrationId.ToString(), "Denied", "Patient registration missing or not owned by caller", correlationId, cancellationToken);
            return ErrorResult(404, "not_found");
        }

        var hasActiveClinicGrant = await dbContext.ClinicPatientGrants
            .AsNoTracking()
            .AnyAsync(g => g.ClinicId == registration.ClinicId
                && g.PatientIdentityId == scope.PatientIdentity.PatientIdentityId
                && g.Status == ClinicPatientGrantStatus.Active
                && g.RevokedAtUtc == null, cancellationToken);
        if (!hasActiveClinicGrant)
        {
            await WriteRedactedAuditAsync(registration.ClinicId, scope.Principal.Id, "patient.history_report_denied", "ClinicPatientGrant", scope.PatientIdentity.PatientIdentityId.ToString(), "Denied", "Active clinic patient grant required", correlationId, cancellationToken);
            return ErrorResult(403, "forbidden");
        }

        var kind = request.ReportKind?.Trim().ToLowerInvariant() ?? string.Empty;
        if (kind is not ("history" or "allergy" or "no_known_allergies"))
            return ErrorResult(400, "invalid_report_kind");

        HistoryEntryType entryType;
        string statement;
        if (kind == "history")
        {
            if (!Enum.TryParse<HistoryEntryType>(request.EntryType, ignoreCase: true, out entryType)
                || entryType == HistoryEntryType.AllergyAssertion)
            {
                return ErrorResult(400, "invalid_entry_type");
            }

            statement = request.Statement?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(statement) || statement.Length > 2000)
                return ErrorResult(400, "statement_required");
        }
        else if (kind == "allergy")
        {
            entryType = HistoryEntryType.AllergyAssertion;
            var allergen = request.Allergen?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(allergen) || allergen.Length > 200)
                return ErrorResult(400, "allergen_required");

            statement = string.IsNullOrWhiteSpace(request.Statement)
                ? $"Patient reported allergy: {allergen}"
                : request.Statement.Trim();
            if (statement.Length > 2000)
                return ErrorResult(400, "statement_too_long");
        }
        else
        {
            entryType = HistoryEntryType.AllergyAssertion;
            statement = string.IsNullOrWhiteSpace(request.Statement)
                ? "Patient reported no known allergies (unverified)."
                : request.Statement.Trim();
            if (statement.Length > 2000)
                return ErrorResult(400, "statement_too_long");
        }

        var utcNow = DateTimeOffset.UtcNow;
        var effectiveAtUtc = request.EffectiveAtUtc ?? utcNow;

        var historyEntry = new HistoryEntry
        {
            Id = Guid.NewGuid(),
            ClinicId = registration.ClinicId,
            PatientRegistrationId = registration.Id,
            Type = entryType,
            Source = ClinicalProvenanceSource.PatientReported,
            Statement = statement,
            EnteredByPrincipalId = scope.Principal.Id,
            EnteredByRole = "Patient",
            VerificationState = ClinicalVerificationState.Unverified,
            EffectiveAtUtc = effectiveAtUtc,
            RecordedAtUtc = utcNow
        };
        dbContext.HistoryEntries.Add(historyEntry);

        AllergyRecord? allergyRecord = null;
        if (kind is "allergy" or "no_known_allergies")
        {
            allergyRecord = new AllergyRecord
            {
                Id = Guid.NewGuid(),
                ClinicId = registration.ClinicId,
                PatientRegistrationId = registration.Id,
                AssertionType = kind == "allergy" ? AllergyAssertionType.Allergy : AllergyAssertionType.NoKnownAllergies,
                Allergen = kind == "allergy" ? request.Allergen!.Trim() : null,
                ReactionSummary = kind == "allergy" ? TrimOrNull(request.ReactionSummary, 500) : null,
                ReportedSeverityLabel = kind == "allergy" ? TrimOrNull(request.ReportedSeverityLabel, 64) : null,
                Source = ClinicalProvenanceSource.PatientReported,
                EnteredByPrincipalId = scope.Principal.Id,
                VerificationState = ClinicalVerificationState.Unverified,
                EffectiveAtUtc = effectiveAtUtc,
                RecordedAtUtc = utcNow,
                HistoryEntryId = historyEntry.Id
            };
            dbContext.AllergyRecords.Add(allergyRecord);

            // Preserve clinician-verified AllergyStatus; only update summary when not clinician-verified.
            if (registration.AllergyStatusVerificationState != AllergyStatusVerificationState.Verified)
            {
                registration.AllergyStatus = kind == "allergy" ? AllergyStatus.Present : AllergyStatus.NoKnownAllergies;
                registration.AllergyStatusSource = AllergyStatusSource.PatientReported;
                registration.AllergyStatusVerificationState = AllergyStatusVerificationState.Unverified;
            }
        }

        registration.Version += 1;
        registration.UpdatedAtUtc = utcNow;

        dbContext.VerificationEvents.Add(new VerificationEvent
        {
            ClinicId = registration.ClinicId,
            PatientRegistrationId = registration.Id,
            Action = "PatientReported",
            HistoryEntryId = historyEntry.Id,
            AllergyRecordId = allergyRecord?.Id,
            VerificationState = ClinicalVerificationState.Unverified,
            Source = ClinicalProvenanceSource.PatientReported,
            RegistrationVersion = registration.Version,
            ActorPrincipalId = scope.Principal.Id,
            ActorRole = "Patient",
            OccurredAtUtc = utcNow
        });

        await dbContext.SaveChangesAsync(cancellationToken);

        await WriteRedactedAuditAsync(
            registration.ClinicId,
            scope.Principal.Id,
            "patient.history_reported",
            "HistoryEntry",
            historyEntry.Id.ToString(),
            "Success",
            $"Patient submitted reportKind={kind} entryType={entryType} chartRef={registration.ChartRef} version={registration.Version}",
            correlationId,
            cancellationToken);

        return new ClinicalOperationResult(201, null, new PatientHistoryReportResultDto(
            registration.Id,
            registration.Version,
            historyEntry.Id,
            allergyRecord?.Id,
            nameof(ClinicalProvenanceSource.PatientReported),
            nameof(ClinicalVerificationState.Unverified),
            utcNow));
    }

    public async Task<ClinicalOperationResult> ListMyPatientRegistrationsAsync(
        ClaimsPrincipal user,
        CancellationToken cancellationToken)
    {
        var scope = await scopeAuth.ResolveAsync(user, cancellationToken);
        if (!scope.IsAuthenticated || scope.Principal is null)
            return ErrorResult(401, "unauthorized");

        if (scope.PatientIdentity is null)
            return ErrorResult(403, "forbidden");

        var activeClinicIds = await dbContext.ClinicPatientGrants
            .AsNoTracking()
            .Where(g => g.PatientIdentityId == scope.PatientIdentity.PatientIdentityId
                && g.Status == ClinicPatientGrantStatus.Active
                && g.RevokedAtUtc == null)
            .Select(g => g.ClinicId)
            .ToListAsync(cancellationToken);

        var registrations = await dbContext.PatientRegistrations
            .AsNoTracking()
            .Where(r => r.PatientIdentityId == scope.PatientIdentity.PatientIdentityId
                && activeClinicIds.Contains(r.ClinicId))
            .OrderBy(r => r.ClinicId)
            .ThenBy(r => r.ChartRef)
            .Select(r => new PatientDemographicsDto(
                r.Id,
                r.ClinicId,
                r.PatientIdentityId,
                r.ChartRef,
                r.FullName,
                r.DateOfBirth,
                r.OperationalPhone,
                r.Version,
                r.CreatedAtUtc))
            .ToListAsync(cancellationToken);

        return new ClinicalOperationResult(200, null, registrations);
    }

    public async Task<ClinicalOperationResult> VerifyOrAmendChartAsync(
        ClaimsPrincipal user,
        Guid patientRegistrationId,
        ChartVerifyRequest request,
        string? purpose,
        string correlationId,
        CancellationToken cancellationToken)
    {
        if (request.ExpectedVersion < 1)
            return ErrorResult(400, "invalid_expected_version");

        var auth = await AuthorizeClinicalReadOrWriteAsync(user, patientRegistrationId, purpose ?? request.Purpose, "chart.verify_denied", correlationId, cancellationToken);
        if (auth.Error is not null || auth.Registration is null || auth.PrincipalId is null || auth.DentistProfileId is null)
            return auth.Error ?? ErrorResult(403, "forbidden");

        var action = request.Action?.Trim() ?? string.Empty;
        if (action is not ("Verify" or "Dispute" or "Amend" or "RecordAllergyStatus"))
            return ErrorResult(400, "invalid_chart_action");

        try
        {
            await using var transaction = await dbContext.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
            await AcquireChartAppLockAsync(transaction, patientRegistrationId, cancellationToken);

            // Re-verify live Dentist membership and live CareGrant inside the transaction.
            var utcNow = DateTimeOffset.UtcNow;
            var hasActiveDentist = await dbContext.Memberships
                .AsNoTracking()
                .AnyAsync(m => m.ClinicId == auth.Registration.ClinicId
                    && m.PrincipalId == auth.PrincipalId.Value
                    && m.Capability == ClinicCapability.Dentist
                    && m.RevokedAtUtc == null
                    && m.ValidFromUtc <= utcNow
                    && (m.ValidUntilUtc == null || m.ValidUntilUtc >= utcNow), cancellationToken);

            var hasActiveCareGrant = await dbContext.ClinicPatientCareGrants
                .AsNoTracking()
                .AnyAsync(g => g.ClinicId == auth.Registration.ClinicId
                    && g.PatientRegistrationId == patientRegistrationId
                    && g.DentistProfileId == auth.DentistProfileId.Value
                    && g.Status == CareGrantStatus.Active
                    && g.RevokedAtUtc == null, cancellationToken);

            if (!hasActiveDentist || !hasActiveCareGrant)
            {
                await transaction.RollbackAsync(cancellationToken);
                await WriteRedactedAuditAsync(auth.Registration.ClinicId, auth.PrincipalId.Value, "chart.verify_denied", "ClinicPatientCareGrant", patientRegistrationId.ToString(), "Denied", "Care grant or dentist membership revoked", correlationId, cancellationToken);
                return ErrorResult(403, "forbidden");
            }

            var registration = await dbContext.PatientRegistrations
                .FirstOrDefaultAsync(r => r.Id == patientRegistrationId, cancellationToken);
            if (registration is null)
            {
                await transaction.RollbackAsync(cancellationToken);
                return ErrorResult(404, "not_found");
            }

            if (registration.Version != request.ExpectedVersion)
            {
                await transaction.RollbackAsync(cancellationToken);
                await WriteRedactedAuditAsync(registration.ClinicId, auth.PrincipalId.Value, "chart.verify_conflict", "PatientRegistration", registration.Id.ToString(), "Conflict", $"ExpectedVersion={request.ExpectedVersion} actualVersion={registration.Version}", correlationId, cancellationToken);
                return ErrorResult(409, "version_conflict");
            }

            var note = TrimOrNull(request.VerificationNote, 1000);
            Guid? eventEntryId = null;
            Guid? eventAllergyId = null;
            Guid? eventSupersedesId = null;
            var eventState = ClinicalVerificationState.Verified;
            var eventSource = ClinicalProvenanceSource.ClinicianRecorded;
            var auditAction = "chart.verified";

            if (action is "Verify" or "Dispute")
            {
                if (!request.TargetEntryId.HasValue && !request.TargetAllergyRecordId.HasValue)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    return ErrorResult(400, "target_entry_required");
                }

                var targetState = action == "Verify" ? ClinicalVerificationState.Verified : ClinicalVerificationState.Disputed;
                eventState = targetState;
                auditAction = action == "Verify" ? "chart.verified" : "chart.disputed";

                if (request.TargetEntryId.HasValue)
                {
                    var entry = await dbContext.HistoryEntries
                        .FirstOrDefaultAsync(h => h.Id == request.TargetEntryId.Value && h.PatientRegistrationId == registration.Id, cancellationToken);
                    if (entry is null)
                    {
                        await transaction.RollbackAsync(cancellationToken);
                        return ErrorResult(404, "not_found");
                    }

                    entry.VerificationState = targetState;
                    entry.VerifiedByPrincipalId = auth.PrincipalId.Value;
                    entry.VerifiedAtUtc = utcNow;
                    entry.VerificationNote = note;
                    eventEntryId = entry.Id;
                    eventSource = entry.Source;

                    var linkedAllergy = await dbContext.AllergyRecords
                        .FirstOrDefaultAsync(a => a.HistoryEntryId == entry.Id && a.PatientRegistrationId == registration.Id, cancellationToken);
                    if (linkedAllergy is not null)
                    {
                        linkedAllergy.VerificationState = targetState;
                        linkedAllergy.VerifiedByPrincipalId = auth.PrincipalId.Value;
                        linkedAllergy.VerifiedAtUtc = utcNow;
                        linkedAllergy.VerificationNote = note;
                        eventAllergyId = linkedAllergy.Id;
                    }
                }

                if (request.TargetAllergyRecordId.HasValue)
                {
                    var allergy = await dbContext.AllergyRecords
                        .FirstOrDefaultAsync(a => a.Id == request.TargetAllergyRecordId.Value && a.PatientRegistrationId == registration.Id, cancellationToken);
                    if (allergy is null)
                    {
                        await transaction.RollbackAsync(cancellationToken);
                        return ErrorResult(404, "not_found");
                    }

                    allergy.VerificationState = targetState;
                    allergy.VerifiedByPrincipalId = auth.PrincipalId.Value;
                    allergy.VerifiedAtUtc = utcNow;
                    allergy.VerificationNote = note;
                    eventAllergyId = allergy.Id;
                    eventSource = allergy.Source;
                }
            }
            else if (action == "Amend")
            {
                if (!request.TargetEntryId.HasValue)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    return ErrorResult(400, "target_entry_required");
                }

                var amendedStatement = request.AmendedStatement?.Trim() ?? string.Empty;
                if (string.IsNullOrWhiteSpace(amendedStatement) || amendedStatement.Length > 2000)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    return ErrorResult(400, "amended_statement_required");
                }

                var priorEntry = await dbContext.HistoryEntries
                    .AsNoTracking()
                    .FirstOrDefaultAsync(h => h.Id == request.TargetEntryId.Value && h.PatientRegistrationId == registration.Id, cancellationToken);
                if (priorEntry is null)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    return ErrorResult(404, "not_found");
                }

                var nextType = priorEntry.Type;
                if (!string.IsNullOrWhiteSpace(request.EntryType) && Enum.TryParse<HistoryEntryType>(request.EntryType, true, out var parsedType))
                    nextType = parsedType;

                var newEntry = new HistoryEntry
                {
                    Id = Guid.NewGuid(),
                    ClinicId = registration.ClinicId,
                    PatientRegistrationId = registration.Id,
                    Type = nextType,
                    Source = ClinicalProvenanceSource.ClinicianRecorded,
                    Statement = amendedStatement,
                    EnteredByPrincipalId = auth.PrincipalId.Value,
                    EnteredByRole = "Dentist",
                    VerificationState = ClinicalVerificationState.Verified,
                    SupersedesEntryId = priorEntry.Id,
                    EffectiveAtUtc = utcNow,
                    RecordedAtUtc = utcNow,
                    VerifiedByPrincipalId = auth.PrincipalId.Value,
                    VerifiedAtUtc = utcNow,
                    VerificationNote = note
                };
                dbContext.HistoryEntries.Add(newEntry);

                var priorAllergy = await dbContext.AllergyRecords
                    .AsNoTracking()
                    .FirstOrDefaultAsync(a => a.HistoryEntryId == priorEntry.Id && a.PatientRegistrationId == registration.Id, cancellationToken);
                if (priorAllergy is not null || nextType == HistoryEntryType.AllergyAssertion)
                {
                    var assertionType = priorAllergy?.AssertionType ?? AllergyAssertionType.Allergy;
                    if (!string.IsNullOrWhiteSpace(request.AllergyAssertionType)
                        && Enum.TryParse<AllergyAssertionType>(request.AllergyAssertionType, true, out var parsedAssertion))
                    {
                        assertionType = parsedAssertion;
                    }

                    var allergen = assertionType == AllergyAssertionType.Allergy
                        ? (TrimOrNull(request.Allergen, 200) ?? priorAllergy?.Allergen)
                        : null;

                    if (assertionType == AllergyAssertionType.Allergy && string.IsNullOrWhiteSpace(allergen))
                    {
                        await transaction.RollbackAsync(cancellationToken);
                        return ErrorResult(400, "allergen_required");
                    }

                    var newAllergy = new AllergyRecord
                    {
                        Id = Guid.NewGuid(),
                        ClinicId = registration.ClinicId,
                        PatientRegistrationId = registration.Id,
                        AssertionType = assertionType,
                        Allergen = allergen,
                        ReactionSummary = assertionType == AllergyAssertionType.Allergy ? TrimOrNull(request.ReactionSummary, 500) : null,
                        ReportedSeverityLabel = assertionType == AllergyAssertionType.Allergy ? TrimOrNull(request.ReportedSeverityLabel, 64) : null,
                        Source = ClinicalProvenanceSource.ClinicianRecorded,
                        EnteredByPrincipalId = auth.PrincipalId.Value,
                        VerificationState = ClinicalVerificationState.Verified,
                        SupersedesAllergyRecordId = priorAllergy?.Id,
                        EffectiveAtUtc = utcNow,
                        RecordedAtUtc = utcNow,
                        VerifiedByPrincipalId = auth.PrincipalId.Value,
                        VerifiedAtUtc = utcNow,
                        VerificationNote = note,
                        HistoryEntryId = newEntry.Id
                    };
                    dbContext.AllergyRecords.Add(newAllergy);
                    eventAllergyId = newAllergy.Id;
                }

                eventEntryId = newEntry.Id;
                eventSupersedesId = priorEntry.Id;
                auditAction = "chart.amended";
            }
            else if (action == "RecordAllergyStatus")
            {
                var statusInput = request.AllergyAssertionType?.Trim() ?? string.Empty;
                if (string.Equals(statusInput, "Unknown", StringComparison.OrdinalIgnoreCase))
                {
                    var unknownEntry = new HistoryEntry
                    {
                        Id = Guid.NewGuid(),
                        ClinicId = registration.ClinicId,
                        PatientRegistrationId = registration.Id,
                        Type = HistoryEntryType.AllergyAssertion,
                        Source = ClinicalProvenanceSource.ClinicianRecorded,
                        Statement = string.IsNullOrWhiteSpace(request.AmendedStatement)
                            ? "Clinician recorded allergy status as Unknown (not assessed)."
                            : request.AmendedStatement.Trim(),
                        EnteredByPrincipalId = auth.PrincipalId.Value,
                        EnteredByRole = "Dentist",
                        VerificationState = ClinicalVerificationState.Verified,
                        EffectiveAtUtc = utcNow,
                        RecordedAtUtc = utcNow,
                        VerifiedByPrincipalId = auth.PrincipalId.Value,
                        VerifiedAtUtc = utcNow,
                        VerificationNote = note
                    };
                    dbContext.HistoryEntries.Add(unknownEntry);
                    registration.AllergyStatus = AllergyStatus.Unknown;
                    registration.AllergyStatusSource = AllergyStatusSource.ClinicianRecorded;
                    registration.AllergyStatusVerificationState = AllergyStatusVerificationState.NotAssessed;
                    eventEntryId = unknownEntry.Id;
                }
                else
                {
                    if (!Enum.TryParse<AllergyAssertionType>(statusInput, ignoreCase: true, out var assertionType))
                    {
                        await transaction.RollbackAsync(cancellationToken);
                        return ErrorResult(400, "invalid_allergy_assertion_type");
                    }

                    var allergen = assertionType == AllergyAssertionType.Allergy ? TrimOrNull(request.Allergen, 200) : null;
                    if (assertionType == AllergyAssertionType.Allergy && string.IsNullOrWhiteSpace(allergen))
                    {
                        await transaction.RollbackAsync(cancellationToken);
                        return ErrorResult(400, "allergen_required");
                    }

                    var statement = !string.IsNullOrWhiteSpace(request.AmendedStatement)
                        ? request.AmendedStatement.Trim()
                        : assertionType == AllergyAssertionType.NoKnownAllergies
                            ? "Clinician verified No Known Allergies."
                            : $"Clinician recorded allergy: {allergen}";

                    var entry = new HistoryEntry
                    {
                        Id = Guid.NewGuid(),
                        ClinicId = registration.ClinicId,
                        PatientRegistrationId = registration.Id,
                        Type = HistoryEntryType.AllergyAssertion,
                        Source = ClinicalProvenanceSource.ClinicianRecorded,
                        Statement = statement,
                        EnteredByPrincipalId = auth.PrincipalId.Value,
                        EnteredByRole = "Dentist",
                        VerificationState = ClinicalVerificationState.Verified,
                        EffectiveAtUtc = utcNow,
                        RecordedAtUtc = utcNow,
                        VerifiedByPrincipalId = auth.PrincipalId.Value,
                        VerifiedAtUtc = utcNow,
                        VerificationNote = note
                    };
                    dbContext.HistoryEntries.Add(entry);

                    var allergy = new AllergyRecord
                    {
                        Id = Guid.NewGuid(),
                        ClinicId = registration.ClinicId,
                        PatientRegistrationId = registration.Id,
                        AssertionType = assertionType,
                        Allergen = allergen,
                        ReactionSummary = assertionType == AllergyAssertionType.Allergy ? TrimOrNull(request.ReactionSummary, 500) : null,
                        ReportedSeverityLabel = assertionType == AllergyAssertionType.Allergy ? TrimOrNull(request.ReportedSeverityLabel, 64) : null,
                        Source = ClinicalProvenanceSource.ClinicianRecorded,
                        EnteredByPrincipalId = auth.PrincipalId.Value,
                        VerificationState = ClinicalVerificationState.Verified,
                        EffectiveAtUtc = utcNow,
                        RecordedAtUtc = utcNow,
                        VerifiedByPrincipalId = auth.PrincipalId.Value,
                        VerifiedAtUtc = utcNow,
                        VerificationNote = note,
                        HistoryEntryId = entry.Id
                    };
                    dbContext.AllergyRecords.Add(allergy);
                    eventEntryId = entry.Id;
                    eventAllergyId = allergy.Id;
                }
            }

            await dbContext.SaveChangesAsync(cancellationToken);

            if (!string.Equals(action, "RecordAllergyStatus", StringComparison.Ordinal)
                || !string.Equals(request.AllergyAssertionType?.Trim(), "Unknown", StringComparison.OrdinalIgnoreCase))
            {
                await RecomputeAllergySummaryAsync(registration, cancellationToken);
            }

            registration.Version += 1;
            registration.UpdatedAtUtc = utcNow;

            dbContext.VerificationEvents.Add(new VerificationEvent
            {
                ClinicId = registration.ClinicId,
                PatientRegistrationId = registration.Id,
                Action = action == "Amend" ? "Amended" : action,
                HistoryEntryId = eventEntryId,
                AllergyRecordId = eventAllergyId,
                SupersedesEntryId = eventSupersedesId,
                VerificationState = eventState,
                Source = eventSource,
                RegistrationVersion = registration.Version,
                ActorPrincipalId = auth.PrincipalId.Value,
                ActorRole = "Dentist",
                VerificationNote = note,
                OccurredAtUtc = utcNow
            });

            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            await WriteRedactedAuditAsync(
                registration.ClinicId,
                auth.PrincipalId.Value,
                auditAction,
                "PatientRegistration",
                registration.Id.ToString(),
                "Success",
                $"Action={action} chartRef={registration.ChartRef} entryId={eventEntryId} expectedVersion={request.ExpectedVersion} newVersion={registration.Version}",
                correlationId,
                cancellationToken);

            return await GetPatientChartInternalAsync(registration, cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return ErrorResult(409, "version_conflict");
        }
    }

    private async Task<ClinicalOperationResult> GetPatientChartInternalAsync(
        PatientRegistration registration,
        CancellationToken cancellationToken)
    {
        var allHistories = await dbContext.HistoryEntries
            .AsNoTracking()
            .Where(h => h.PatientRegistrationId == registration.Id)
            .OrderByDescending(h => h.RecordedAtUtc)
            .ThenByDescending(h => h.Id)
            .ToListAsync(cancellationToken);

        var supersededHistoryIds = allHistories
            .Where(h => h.SupersedesEntryId.HasValue)
            .Select(h => h.SupersedesEntryId!.Value)
            .ToHashSet();

        var allAllergies = await dbContext.AllergyRecords
            .AsNoTracking()
            .Where(a => a.PatientRegistrationId == registration.Id)
            .OrderByDescending(a => a.RecordedAtUtc)
            .ThenByDescending(a => a.Id)
            .ToListAsync(cancellationToken);

        var supersededAllergyIds = allAllergies
            .Where(a => a.SupersedesAllergyRecordId.HasValue)
            .Select(a => a.SupersedesAllergyRecordId!.Value)
            .ToHashSet();

        return new ClinicalOperationResult(200, null, new PatientChartDto(
            registration.Id,
            registration.ClinicId,
            registration.ChartRef,
            registration.FullName,
            registration.Version,
            new AllergyContextDto(
                registration.AllergyStatus.ToString(),
                registration.AllergyStatusSource.ToString(),
                registration.AllergyStatusVerificationState.ToString(),
                allAllergies.Where(a => !supersededAllergyIds.Contains(a.Id)).Select(ToAllergyDto).ToList()),
            allHistories.Where(h => !supersededHistoryIds.Contains(h.Id)).Select(ToHistoryDto).ToList(),
            ChartDisclaimers));
    }

    private async Task RecomputeAllergySummaryAsync(PatientRegistration registration, CancellationToken cancellationToken)
    {
        var records = await dbContext.AllergyRecords
            .AsNoTracking()
            .Where(a => a.PatientRegistrationId == registration.Id)
            .OrderByDescending(a => a.RecordedAtUtc)
            .ThenByDescending(a => a.Id)
            .ToListAsync(cancellationToken);

        var supersededIds = records
            .Where(r => r.SupersedesAllergyRecordId.HasValue)
            .Select(r => r.SupersedesAllergyRecordId!.Value)
            .ToHashSet();

        var active = records.Where(r => !supersededIds.Contains(r.Id)).ToList();
        if (active.Count == 0)
            return;

        var verifiedAllergy = active.FirstOrDefault(r => r.VerificationState == ClinicalVerificationState.Verified && r.AssertionType == AllergyAssertionType.Allergy);
        if (verifiedAllergy is not null)
        {
            registration.AllergyStatus = AllergyStatus.Present;
            registration.AllergyStatusSource = MapSource(verifiedAllergy.Source);
            registration.AllergyStatusVerificationState = AllergyStatusVerificationState.Verified;
            return;
        }

        var verifiedNka = active.FirstOrDefault(r => r.VerificationState == ClinicalVerificationState.Verified && r.AssertionType == AllergyAssertionType.NoKnownAllergies);
        if (verifiedNka is not null)
        {
            registration.AllergyStatus = AllergyStatus.NoKnownAllergies;
            registration.AllergyStatusSource = MapSource(verifiedNka.Source);
            registration.AllergyStatusVerificationState = AllergyStatusVerificationState.Verified;
            return;
        }

        var latest = active[0];
        registration.AllergyStatus = latest.AssertionType == AllergyAssertionType.Allergy ? AllergyStatus.Present : AllergyStatus.NoKnownAllergies;
        registration.AllergyStatusSource = MapSource(latest.Source);
        registration.AllergyStatusVerificationState = latest.VerificationState switch
        {
            ClinicalVerificationState.Verified => AllergyStatusVerificationState.Verified,
            ClinicalVerificationState.Disputed => AllergyStatusVerificationState.Disputed,
            _ => AllergyStatusVerificationState.Unverified
        };
    }

    private async Task<(ClinicalOperationResult? Error, PatientRegistration? Registration, Guid? PrincipalId, Guid? DentistProfileId)> AuthorizeClinicalReadOrWriteAsync(
        ClaimsPrincipal user,
        Guid patientRegistrationId,
        string? purpose,
        string deniedAuditAction,
        string correlationId,
        CancellationToken cancellationToken)
    {
        var scope = await scopeAuth.ResolveAsync(user, cancellationToken);
        if (!scope.IsAuthenticated || scope.Principal is null)
            return (ErrorResult(401, "unauthorized"), null, null, null);

        var registration = await dbContext.PatientRegistrations
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.Id == patientRegistrationId, cancellationToken);

        if (registration is null)
            return (ErrorResult(404, "not_found"), null, null, null);

        var isDentist = HasActiveCapability(scope, registration.ClinicId, ClinicCapability.Dentist);
        if (!isDentist)
        {
            var isSameClinicStaffOrReviewer =
                HasActiveCapability(scope, registration.ClinicId, ClinicCapability.Receptionist)
                || HasActiveCapability(scope, registration.ClinicId, ClinicCapability.ClinicAdmin)
                || scope.Memberships.Any(m => m.Capability == nameof(ClinicCapability.PlatformReviewer));

            await WriteRedactedAuditAsync(
                isSameClinicStaffOrReviewer ? registration.ClinicId : null,
                scope.Principal.Id,
                deniedAuditAction,
                "PatientRegistration",
                registration.Id.ToString(),
                "Denied",
                "Caller lacks active Dentist scope for registration clinic",
                correlationId,
                cancellationToken);

            return (ErrorResult(isSameClinicStaffOrReviewer ? 403 : 404, isSameClinicStaffOrReviewer ? "forbidden" : "not_found"), null, null, null);
        }

        var dentistProfile = await dbContext.DentistProfiles
            .AsNoTracking()
            .FirstOrDefaultAsync(d => d.ClinicId == registration.ClinicId && d.PrincipalId == scope.Principal.Id && d.IsActive, cancellationToken);

        if (dentistProfile is null)
        {
            await WriteRedactedAuditAsync(registration.ClinicId, scope.Principal.Id, deniedAuditAction, "DentistProfile", registration.Id.ToString(), "Denied", "Active dentist profile not found", correlationId, cancellationToken);
            return (ErrorResult(403, "forbidden"), null, null, null);
        }

        var hasActiveGrant = await dbContext.ClinicPatientCareGrants
            .AsNoTracking()
            .AnyAsync(g => g.ClinicId == registration.ClinicId
                && g.PatientRegistrationId == registration.Id
                && g.DentistProfileId == dentistProfile.Id
                && g.Status == CareGrantStatus.Active
                && g.RevokedAtUtc == null, cancellationToken);

        if (!hasActiveGrant)
        {
            await WriteRedactedAuditAsync(registration.ClinicId, scope.Principal.Id, deniedAuditAction, "ClinicPatientCareGrant", registration.Id.ToString(), "Denied", "Missing or revoked ClinicPatientCareGrant", correlationId, cancellationToken);
            return (ErrorResult(403, "forbidden"), null, null, null);
        }

        var trimmedPurpose = purpose?.Trim();
        if (!string.Equals(trimmedPurpose, "direct_care", StringComparison.Ordinal))
        {
            await WriteRedactedAuditAsync(registration.ClinicId, scope.Principal.Id, deniedAuditAction, "PatientRegistration", registration.Id.ToString(), "Denied", $"Invalid or missing purpose={trimmedPurpose ?? "none"}", correlationId, cancellationToken);
            return (ErrorResult(403, "invalid_purpose"), null, null, null);
        }

        return (null, registration, scope.Principal.Id, dentistProfile.Id);
    }

    private async Task<bool> HasActiveCareGrantAsync(
        int clinicId,
        Guid patientRegistrationId,
        Guid principalId,
        CancellationToken cancellationToken)
    {
        var dentistProfileId = await dbContext.DentistProfiles
            .AsNoTracking()
            .Where(d => d.ClinicId == clinicId && d.PrincipalId == principalId && d.IsActive)
            .Select(d => (Guid?)d.Id)
            .FirstOrDefaultAsync(cancellationToken);

        if (!dentistProfileId.HasValue)
            return false;

        return await dbContext.ClinicPatientCareGrants
            .AsNoTracking()
            .AnyAsync(g => g.ClinicId == clinicId
                && g.PatientRegistrationId == patientRegistrationId
                && g.DentistProfileId == dentistProfileId.Value
                && g.Status == CareGrantStatus.Active
                && g.RevokedAtUtc == null, cancellationToken);
    }

    private async Task AcquireChartAppLockAsync(
        IDbContextTransaction transaction,
        Guid patientRegistrationId,
        CancellationToken cancellationToken)
    {
        var connection = dbContext.Database.GetDbConnection();
        await using var command = connection.CreateCommand();
        command.Transaction = transaction.GetDbTransaction();
        command.CommandText = """
            DECLARE @result int;
            EXEC @result = sp_getapplock @Resource = @lockResource, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 10000;
            SELECT @result;
            """;

        var param = command.CreateParameter();
        param.ParameterName = "@lockResource";
        param.Value = $"chart:{patientRegistrationId:N}";
        command.Parameters.Add(param);

        var resultObj = await command.ExecuteScalarAsync(cancellationToken);
        var resultCode = Convert.ToInt32(resultObj, CultureInfo.InvariantCulture);
        if (resultCode is -1 or -3)
            throw new DbUpdateConcurrencyException("Failed to acquire chart lock.");
    }

    private async Task WriteRedactedAuditAsync(
        int? clinicId,
        Guid? actorPrincipalId,
        string action,
        string resourceType,
        string resourceId,
        string outcome,
        string reason,
        string correlationId,
        CancellationToken cancellationToken)
    {
        await auditWriter.WriteAsync(new AuditEntry(
            clinicId,
            actorPrincipalId,
            action,
            resourceType,
            resourceId,
            outcome,
            reason,
            correlationId), cancellationToken);
    }

    private static bool HasActiveCapability(ScopeResolutionResult scope, int clinicId, ClinicCapability capability) =>
        scope.Memberships.Any(m => m.ClinicId == clinicId && m.Capability == capability.ToString());

    private static string NormalizePurpose(string? supplied, string defaultPurpose) =>
        string.IsNullOrWhiteSpace(supplied) ? defaultPurpose : supplied.Trim();

    private static string? TrimOrNull(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        var trimmed = value.Trim();
        return trimmed.Length <= maxLength ? trimmed : trimmed[..maxLength];
    }

    private static AllergyStatusSource MapSource(ClinicalProvenanceSource source) => source switch
    {
        ClinicalProvenanceSource.ClinicianRecorded => AllergyStatusSource.ClinicianRecorded,
        ClinicalProvenanceSource.PatientReported => AllergyStatusSource.PatientReported,
        _ => AllergyStatusSource.None
    };

    private static PatientDemographicsDto ToDemographicsDto(PatientRegistration r) => new(
        r.Id,
        r.ClinicId,
        r.PatientIdentityId,
        r.ChartRef,
        r.FullName,
        r.DateOfBirth,
        r.OperationalPhone,
        r.Version,
        r.CreatedAtUtc);

    private static HistoryEntryDto ToHistoryDto(HistoryEntry h) => new(
        h.Id,
        h.Type.ToString(),
        h.Source.ToString(),
        h.EnteredByRole,
        h.EnteredByPrincipalId,
        h.VerificationState.ToString(),
        h.EffectiveAtUtc,
        h.RecordedAtUtc,
        h.VerifiedByPrincipalId,
        h.VerifiedAtUtc,
        h.VerificationNote,
        h.SupersedesEntryId,
        h.Statement);

    private static AllergyRecordDto ToAllergyDto(AllergyRecord a) => new(
        a.Id,
        a.AssertionType.ToString(),
        a.Allergen,
        a.ReactionSummary,
        a.ReportedSeverityLabel,
        a.Source.ToString(),
        a.VerificationState.ToString(),
        a.SupersedesAllergyRecordId,
        a.EffectiveAtUtc,
        a.RecordedAtUtc,
        a.VerifiedByPrincipalId,
        a.VerifiedAtUtc,
        a.VerificationNote,
        a.HistoryEntryId);

    private static ClinicalOperationResult ErrorResult(int statusCode, string errorCode) =>
        new(statusCode, errorCode, null);
}
