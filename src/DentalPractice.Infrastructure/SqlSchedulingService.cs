using System.Data;
using System.Globalization;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DentalPractice.Application;
using DentalPractice.Domain;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace DentalPractice.Infrastructure;

public sealed class SqlSchedulingService(
    DentalPracticeDbContext dbContext,
    IScopeAuthorizationService scopeAuth,
    IAuditWriter auditWriter) : ISchedulingService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<IReadOnlyList<PublicClinicProjection>> GetPublicClinicsAsync(
        string? town,
        CancellationToken cancellationToken)
    {
        var query = dbContext.Clinics
            .AsNoTracking()
            .Where(c => c.IsActive);

        if (!string.IsNullOrWhiteSpace(town))
        {
            var normalizedTown = town.Trim().ToLowerInvariant();
            query = query.Where(c => c.Town.ToLower().Contains(normalizedTown));
        }

        var clinics = await query
            .OrderBy(c => c.Id)
            .ToListAsync(cancellationToken);

        var clinicIds = clinics.Select(c => c.Id).ToList();
        var activeDentistIds = await dbContext.Memberships
            .AsNoTracking()
            .Where(m => clinicIds.Contains(m.ClinicId)
                && m.Capability == ClinicCapability.Dentist
                && m.RevokedAtUtc == null)
            .Select(m => new { m.ClinicId, m.PrincipalId })
            .ToListAsync(cancellationToken);

        var activeSet = activeDentistIds
            .Select(x => (x.ClinicId, x.PrincipalId))
            .ToHashSet();

        // Public projection intentionally exposes DentistProfile.Id and DisplayName only, never PrincipalId or UserName.
        var dentists = await dbContext.DentistProfiles
            .AsNoTracking()
            .Where(d => clinicIds.Contains(d.ClinicId) && d.IsActive && d.Principal!.IsActive)
            .OrderBy(d => d.Principal!.DisplayName)
            .Select(d => new
            {
                d.Id,
                d.ClinicId,
                d.PrincipalId,
                DisplayName = d.Principal!.DisplayName,
                d.Specialty
            })
            .ToListAsync(cancellationToken);

        var dentistsByClinic = dentists
            .Where(d => activeSet.Contains((d.ClinicId, d.PrincipalId)))
            .GroupBy(d => d.ClinicId)
            .ToDictionary(
                g => g.Key,
                g => (IReadOnlyList<PublicDentistProjection>)g
                    .Select(d => new PublicDentistProjection(d.Id, d.DisplayName, d.Specialty))
                    .ToList());

        return clinics.Select(c => new PublicClinicProjection(
            c.Id,
            c.Code,
            c.Name,
            c.Town,
            c.Timezone,
            c.Latitude,
            c.Longitude,
            dentistsByClinic.GetValueOrDefault(c.Id, []))).ToList();
    }

    public async Task<(int StatusCode, AvailableSlotsResponse? Response, string? ErrorCode)> GetAvailableSlotsAsync(
        int clinicId,
        DateOnly date,
        Guid? dentistId,
        CancellationToken cancellationToken)
    {
        var clinic = await dbContext.Clinics
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == clinicId && c.IsActive, cancellationToken);

        if (clinic is null)
            return (404, null, "not_found");

        if (dentistId.HasValue)
        {
            var dentistExistsInClinic = await dbContext.DentistProfiles
                .AsNoTracking()
                .AnyAsync(d => d.Id == dentistId.Value && d.ClinicId == clinicId && d.IsActive, cancellationToken);

            if (!dentistExistsInClinic)
                return (404, null, "not_found");
        }

        var (dayStartUtc, dayEndUtc) = SlotScheduleHelper.GetUtcDayBounds(date, clinic.Timezone);

        var rulesQuery = dbContext.AvailabilityRules
            .AsNoTracking()
            .Include(r => r.Dentist!)
                .ThenInclude(d => d.Principal!)
            .Where(r => r.ClinicId == clinicId
                && r.IsActive
                && r.Dentist!.IsActive
                && r.Dentist.Principal!.IsActive
                && r.EffectiveFromUtc < dayEndUtc
                && (r.EffectiveToUtc == null || r.EffectiveToUtc > dayStartUtc));

        if (dentistId.HasValue)
            rulesQuery = rulesQuery.Where(r => r.DentistId == dentistId.Value);

        var rules = await rulesQuery.ToListAsync(cancellationToken);

        var activeClaims = await dbContext.SlotClaims
            .AsNoTracking()
            .Where(c => c.ClinicId == clinicId
                && c.IsActive
                && c.StartUtc < dayEndUtc
                && c.EndUtc > dayStartUtc)
            .Select(c => new { c.DentistId, c.StartUtc, c.EndUtc })
            .ToListAsync(cancellationToken);

        var slots = new List<AvailableSlotDto>();
        foreach (var rule in rules)
        {
            var dentistName = rule.Dentist?.Principal?.DisplayName ?? string.Empty;
            var specialty = rule.Dentist?.Specialty ?? string.Empty;

            foreach (var slot in SlotScheduleHelper.GenerateSlotsForDate(date, rule))
            {
                var isClaimed = activeClaims.Any(c =>
                    c.DentistId == rule.DentistId
                    && c.StartUtc < slot.EndUtc
                    && c.EndUtc > slot.StartUtc);

                if (isClaimed)
                    continue;

                slots.Add(new AvailableSlotDto(
                    rule.DentistId,
                    dentistName,
                    specialty,
                    slot.StartUtc,
                    slot.EndUtc,
                    slot.LocalStart.ToString("yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture),
                    slot.LocalEnd.ToString("yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture),
                    SlotScheduleHelper.FormatDisplayRange(slot.StartUtc, slot.EndUtc, rule.LocalTimezone)));
            }
        }

        var ordered = slots
            .OrderBy(s => s.StartUtc)
            .ThenBy(s => s.DentistName, StringComparer.Ordinal)
            .ToList();

        return (200, new AvailableSlotsResponse(
            clinic.Id,
            clinic.Code,
            clinic.Name,
            clinic.Timezone,
            date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ordered), null);
    }

    public async Task<SchedulingOperationResult> BookAppointmentAsync(
        ClaimsPrincipal user,
        BookAppointmentRequest request,
        string idempotencyKey,
        string correlationId,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(idempotencyKey))
            return ErrorResult(400, "missing_idempotency_key");

        if (request.EndUtc <= request.StartUtc)
            return ErrorResult(400, "invalid_slot_interval");

        var scope = await scopeAuth.ResolveAsync(user, cancellationToken);
        if (!scope.IsAuthenticated || scope.Principal is null)
            return ErrorResult(401, "unauthorized");

        var callerPrincipalId = scope.Principal.Id;
        var actorKey = BuildActorKey(callerPrincipalId);
        const string operation = "BookAppointment";
        var requestHash = ComputeBookRequestHash(request);

        var fastIdem = await FindIdempotencyRecordAsync(actorKey, operation, idempotencyKey, cancellationToken);
        if (fastIdem is not null)
            return await TryReplayIdempotencyAsync(scope, fastIdem, IdempotencyOperationKind.Book, requestHash, correlationId, cancellationToken);

        var isReceptionist = HasActiveCapability(scope, request.ClinicId, ClinicCapability.Receptionist);

        Guid patientIdentityId;
        if (isReceptionist)
        {
            if (!request.PatientIdentityId.HasValue)
                return ErrorResult(400, "patient_identity_required");

            var targetExists = await dbContext.PatientIdentities
                .AsNoTracking()
                .AnyAsync(p => p.Id == request.PatientIdentityId.Value, cancellationToken);

            if (!targetExists)
                return ErrorResult(404, "not_found");

            patientIdentityId = request.PatientIdentityId.Value;
        }
        else
        {
            if (scope.PatientIdentity is null)
            {
                await WriteDeniedAuditAsync(request.ClinicId, callerPrincipalId, "AppointmentBook", "Appointment", "new", "Caller lacks PatientIdentity or Receptionist scope", correlationId, cancellationToken);
                return ErrorResult(403, "forbidden");
            }

            if (request.PatientIdentityId.HasValue && request.PatientIdentityId.Value != scope.PatientIdentity.PatientIdentityId)
            {
                await WriteDeniedAuditAsync(request.ClinicId, callerPrincipalId, "AppointmentBook", "Appointment", request.PatientIdentityId.Value.ToString(), "Cross-patient booking denied", correlationId, cancellationToken);
                return ErrorResult(404, "not_found");
            }

            patientIdentityId = scope.PatientIdentity.PatientIdentityId;

            if (await HasRevokedGrantOnlyAsync(request.ClinicId, patientIdentityId, cancellationToken))
            {
                await WriteDeniedAuditAsync(request.ClinicId, callerPrincipalId, "AppointmentBook", "ClinicPatientGrant", patientIdentityId.ToString(), "Clinic patient grant revoked", correlationId, cancellationToken);
                return ErrorResult(403, "forbidden");
            }
        }

        try
        {
            await using var transaction = await dbContext.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);

            await AcquireAppLockAsync(transaction, BuildSlotLockResource(request.ClinicId, request.DentistId), cancellationToken);

            var existingIdem = await FindIdempotencyRecordAsync(actorKey, operation, idempotencyKey, cancellationToken);
            if (existingIdem is not null)
            {
                await transaction.RollbackAsync(cancellationToken);
                return await TryReplayIdempotencyAsync(scope, existingIdem, IdempotencyOperationKind.Book, requestHash, correlationId, cancellationToken);
            }

            var clinic = await dbContext.Clinics
                .AsNoTracking()
                .FirstOrDefaultAsync(c => c.Id == request.ClinicId && c.IsActive, cancellationToken);
            if (clinic is null)
            {
                await transaction.RollbackAsync(cancellationToken);
                return ErrorResult(404, "not_found");
            }

            var dentistValid = await dbContext.DentistProfiles
                .AsNoTracking()
                .AnyAsync(d => d.Id == request.DentistId && d.ClinicId == request.ClinicId && d.IsActive && d.Principal!.IsActive, cancellationToken);
            if (!dentistValid)
            {
                await transaction.RollbackAsync(cancellationToken);
                return ErrorResult(404, "not_found");
            }

            var rules = await dbContext.AvailabilityRules
                .AsNoTracking()
                .Where(r => r.ClinicId == request.ClinicId && r.DentistId == request.DentistId && r.IsActive)
                .ToListAsync(cancellationToken);

            if (!SlotScheduleHelper.IsSlotWithinAvailability(request.StartUtc, request.EndUtc, rules))
            {
                await transaction.RollbackAsync(cancellationToken);
                return ErrorResult(409, "slot_outside_availability");
            }

            var overlapExists = await dbContext.SlotClaims
                .AnyAsync(c => c.ClinicId == request.ClinicId
                    && c.DentistId == request.DentistId
                    && c.IsActive
                    && c.StartUtc < request.EndUtc
                    && c.EndUtc > request.StartUtc, cancellationToken);

            if (overlapExists)
            {
                await transaction.RollbackAsync(cancellationToken);
                return ErrorResult(409, "slot_already_claimed");
            }

            var utcNow = DateTimeOffset.UtcNow;

            var hasGrant = await dbContext.ClinicPatientGrants
                .AnyAsync(g => g.ClinicId == request.ClinicId && g.PatientIdentityId == patientIdentityId, cancellationToken);

            if (!hasGrant)
            {
                dbContext.ClinicPatientGrants.Add(new ClinicPatientGrant
                {
                    Id = Guid.NewGuid(),
                    ClinicId = request.ClinicId,
                    PatientIdentityId = patientIdentityId,
                    Status = ClinicPatientGrantStatus.Active,
                    GrantedAtUtc = utcNow
                });
            }

            var appointment = new Appointment
            {
                Id = Guid.NewGuid(),
                ClinicId = request.ClinicId,
                DentistId = request.DentistId,
                PatientIdentityId = patientIdentityId,
                StartUtc = request.StartUtc,
                EndUtc = request.EndUtc,
                Status = AppointmentStatus.Booked,
                Version = 1,
                ReasonCode = NormalizeReasonCode(request.ReasonCode),
                CreatedAtUtc = utcNow,
                UpdatedAtUtc = utcNow
            };

            var claim = new SlotClaim
            {
                Id = Guid.NewGuid(),
                ClinicId = request.ClinicId,
                DentistId = request.DentistId,
                StartUtc = request.StartUtc,
                EndUtc = request.EndUtc,
                AppointmentId = appointment.Id,
                IsActive = true,
                ClaimedAtUtc = utcNow
            };

            var evt = new AppointmentEvent
            {
                AppointmentId = appointment.Id,
                ClinicId = request.ClinicId,
                EventType = "Booked",
                FromStatus = null,
                ToStatus = nameof(AppointmentStatus.Booked),
                NewStartUtc = request.StartUtc,
                NewEndUtc = request.EndUtc,
                NewVersion = 1,
                ReasonCode = appointment.ReasonCode,
                ActorPrincipalId = callerPrincipalId,
                OccurredAtUtc = utcNow
            };

            dbContext.Appointments.Add(appointment);
            dbContext.SlotClaims.Add(claim);
            dbContext.AppointmentEvents.Add(evt);
            await dbContext.SaveChangesAsync(cancellationToken);

            var dto = await LoadAppointmentDtoAsync(appointment.Id, cancellationToken);
            var jsonBody = JsonSerializer.Serialize(dto, JsonOptions);

            dbContext.IdempotencyRecords.Add(new IdempotencyRecord
            {
                Id = Guid.NewGuid(),
                ActorKey = actorKey,
                Operation = operation,
                IdempotencyKey = idempotencyKey.Trim(),
                RequestHash = requestHash,
                ResourceId = appointment.Id.ToString(),
                ResponseStatusCode = 201,
                ResponseBodyJson = jsonBody,
                CreatedAtUtc = utcNow
            });
            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            await auditWriter.WriteAsync(new AuditEntry(
                request.ClinicId,
                callerPrincipalId,
                "AppointmentBooked",
                "Appointment",
                appointment.Id.ToString(),
                "Success",
                "Booked appointment with active slot claim",
                correlationId), cancellationToken);

            return new SchedulingOperationResult(201, jsonBody, dto);
        }
        catch (ConcurrencyConflictException)
        {
            return ErrorResult(409, "slot_already_claimed");
        }
        catch (DbUpdateConcurrencyException)
        {
            return ErrorResult(409, "slot_already_claimed");
        }
        catch (DbUpdateException ex) when (IsConflictDbException(ex))
        {
            dbContext.ChangeTracker.Clear();
            var raceIdem = await FindIdempotencyRecordAsync(actorKey, operation, idempotencyKey, cancellationToken);
            if (raceIdem is not null)
                return await TryReplayIdempotencyAsync(scope, raceIdem, IdempotencyOperationKind.Book, requestHash, correlationId, cancellationToken);

            return ErrorResult(409, "slot_already_claimed");
        }
        catch (SqlException ex) when (IsConflictSqlNumber(ex.Number))
        {
            return ErrorResult(409, "slot_already_claimed");
        }
    }

    public async Task<SchedulingOperationResult> RescheduleAppointmentAsync(
        ClaimsPrincipal user,
        Guid appointmentId,
        RescheduleAppointmentRequest request,
        string idempotencyKey,
        string correlationId,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(idempotencyKey))
            return ErrorResult(400, "missing_idempotency_key");

        if (request.ExpectedVersion < 1 || request.EndUtc <= request.StartUtc || string.IsNullOrWhiteSpace(request.ReasonCode))
            return ErrorResult(400, "invalid_reschedule_request");

        var scope = await scopeAuth.ResolveAsync(user, cancellationToken);
        if (!scope.IsAuthenticated || scope.Principal is null)
            return ErrorResult(401, "unauthorized");

        var callerPrincipalId = scope.Principal.Id;
        var actorKey = BuildActorKey(callerPrincipalId);
        var operation = $"RescheduleAppointment:{appointmentId:N}";
        var requestHash = ComputeRescheduleRequestHash(appointmentId, request);

        var fastIdem = await FindIdempotencyRecordAsync(actorKey, operation, idempotencyKey, cancellationToken);
        if (fastIdem is not null)
            return await TryReplayIdempotencyAsync(scope, fastIdem, IdempotencyOperationKind.Reschedule, requestHash, correlationId, cancellationToken);

        var precheck = await dbContext.Appointments
            .AsNoTracking()
            .Where(a => a.Id == appointmentId)
            .Select(a => new { a.Id, a.ClinicId, a.DentistId, a.PatientIdentityId })
            .FirstOrDefaultAsync(cancellationToken);

        if (precheck is null || !IsOwnerOrClinicReceptionist(scope, precheck.ClinicId, precheck.PatientIdentityId))
        {
            await WriteDeniedAuditAsync(precheck?.ClinicId, callerPrincipalId, "AppointmentReschedule", "Appointment", appointmentId.ToString(), "Unauthorized or missing appointment", correlationId, cancellationToken);
            return ErrorResult(404, "not_found");
        }

        if (!HasActiveCapability(scope, precheck.ClinicId, ClinicCapability.Receptionist)
            && await HasRevokedGrantOnlyAsync(precheck.ClinicId, precheck.PatientIdentityId, cancellationToken))
        {
            await WriteDeniedAuditAsync(precheck.ClinicId, callerPrincipalId, "AppointmentReschedule", "ClinicPatientGrant", precheck.PatientIdentityId.ToString(), "Clinic patient grant revoked", correlationId, cancellationToken);
            return ErrorResult(403, "forbidden");
        }

        var targetDentistId = request.DentistId ?? precheck.DentistId;

        try
        {
            await using var transaction = await dbContext.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);

            foreach (var dentistToLock in GetOrderedLockIds(precheck.DentistId, targetDentistId))
            {
                await AcquireAppLockAsync(transaction, BuildSlotLockResource(precheck.ClinicId, dentistToLock), cancellationToken);
            }

            var existingIdem = await FindIdempotencyRecordAsync(actorKey, operation, idempotencyKey, cancellationToken);
            if (existingIdem is not null)
            {
                await transaction.RollbackAsync(cancellationToken);
                return await TryReplayIdempotencyAsync(scope, existingIdem, IdempotencyOperationKind.Reschedule, requestHash, correlationId, cancellationToken);
            }

            var appointment = await dbContext.Appointments
                .FirstOrDefaultAsync(a => a.Id == appointmentId, cancellationToken);

            if (appointment is null)
            {
                await transaction.RollbackAsync(cancellationToken);
                return ErrorResult(404, "not_found");
            }

            if (appointment.Status != AppointmentStatus.Booked)
            {
                await transaction.RollbackAsync(cancellationToken);
                return ErrorResult(409, "invalid_appointment_status");
            }

            if (appointment.Version != request.ExpectedVersion)
            {
                await transaction.RollbackAsync(cancellationToken);
                return ErrorResult(409, "version_conflict");
            }

            targetDentistId = request.DentistId ?? appointment.DentistId;
            var dentistValid = await dbContext.DentistProfiles
                .AsNoTracking()
                .AnyAsync(d => d.Id == targetDentistId && d.ClinicId == appointment.ClinicId && d.IsActive && d.Principal!.IsActive, cancellationToken);
            if (!dentistValid)
            {
                await transaction.RollbackAsync(cancellationToken);
                return ErrorResult(404, "not_found");
            }

            if (targetDentistId == appointment.DentistId
                && request.StartUtc == appointment.StartUtc
                && request.EndUtc == appointment.EndUtc)
            {
                await transaction.RollbackAsync(cancellationToken);
                return ErrorResult(409, "same_slot");
            }

            var rules = await dbContext.AvailabilityRules
                .AsNoTracking()
                .Where(r => r.ClinicId == appointment.ClinicId && r.DentistId == targetDentistId && r.IsActive)
                .ToListAsync(cancellationToken);

            if (!SlotScheduleHelper.IsSlotWithinAvailability(request.StartUtc, request.EndUtc, rules))
            {
                await transaction.RollbackAsync(cancellationToken);
                return ErrorResult(409, "slot_outside_availability");
            }

            var destinationOccupied = await dbContext.SlotClaims
                .AnyAsync(c => c.ClinicId == appointment.ClinicId
                    && c.DentistId == targetDentistId
                    && c.IsActive
                    && c.AppointmentId != appointment.Id
                    && c.StartUtc < request.EndUtc
                    && c.EndUtc > request.StartUtc, cancellationToken);

            if (destinationOccupied)
            {
                await transaction.RollbackAsync(cancellationToken);
                return ErrorResult(409, "slot_already_claimed");
            }

            var originalClaims = await dbContext.SlotClaims
                .Where(c => c.AppointmentId == appointment.Id && c.IsActive)
                .ToListAsync(cancellationToken);

            var utcNow = DateTimeOffset.UtcNow;
            var priorStart = appointment.StartUtc;
            var priorEnd = appointment.EndUtc;
            var priorVersion = appointment.Version;
            var nextVersion = priorVersion + 1;
            var reasonCode = NormalizeReasonCode(request.ReasonCode) ?? "RESCHEDULED";

            // Claim destination slot and persist rescheduled appointment state BEFORE releasing original SlotClaim.
            var newClaim = new SlotClaim
            {
                Id = Guid.NewGuid(),
                ClinicId = appointment.ClinicId,
                DentistId = targetDentistId,
                StartUtc = request.StartUtc,
                EndUtc = request.EndUtc,
                AppointmentId = appointment.Id,
                IsActive = true,
                ClaimedAtUtc = utcNow
            };
            dbContext.SlotClaims.Add(newClaim);
            await dbContext.SaveChangesAsync(cancellationToken);

            appointment.RescheduledFromAppointmentId = appointment.Id;
            appointment.RescheduledFromStartUtc = priorStart;
            appointment.RescheduledFromEndUtc = priorEnd;
            appointment.RescheduledFromVersion = priorVersion;
            appointment.DentistId = targetDentistId;
            appointment.StartUtc = request.StartUtc;
            appointment.EndUtc = request.EndUtc;
            appointment.Version = nextVersion;
            appointment.ReasonCode = reasonCode;
            appointment.UpdatedAtUtc = utcNow;

            dbContext.AppointmentEvents.Add(new AppointmentEvent
            {
                AppointmentId = appointment.Id,
                ClinicId = appointment.ClinicId,
                EventType = "Rescheduled",
                FromStatus = nameof(AppointmentStatus.Booked),
                ToStatus = nameof(AppointmentStatus.Booked),
                PriorStartUtc = priorStart,
                PriorEndUtc = priorEnd,
                PriorVersion = priorVersion,
                NewStartUtc = request.StartUtc,
                NewEndUtc = request.EndUtc,
                NewVersion = nextVersion,
                ReasonCode = reasonCode,
                ActorPrincipalId = callerPrincipalId,
                OccurredAtUtc = utcNow
            });
            await dbContext.SaveChangesAsync(cancellationToken);

            foreach (var oldClaim in originalClaims)
            {
                oldClaim.IsActive = false;
            }
            await dbContext.SaveChangesAsync(cancellationToken);

            var dto = await LoadAppointmentDtoAsync(appointment.Id, cancellationToken);
            var jsonBody = JsonSerializer.Serialize(dto, JsonOptions);

            dbContext.IdempotencyRecords.Add(new IdempotencyRecord
            {
                Id = Guid.NewGuid(),
                ActorKey = actorKey,
                Operation = operation,
                IdempotencyKey = idempotencyKey.Trim(),
                RequestHash = requestHash,
                ResourceId = appointment.Id.ToString(),
                ResponseStatusCode = 200,
                ResponseBodyJson = jsonBody,
                CreatedAtUtc = utcNow
            });
            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            await auditWriter.WriteAsync(new AuditEntry(
                appointment.ClinicId,
                callerPrincipalId,
                "AppointmentRescheduled",
                "Appointment",
                appointment.Id.ToString(),
                "Success",
                $"Rescheduled from version {priorVersion} to {nextVersion}",
                correlationId), cancellationToken);

            return new SchedulingOperationResult(200, jsonBody, dto);
        }
        catch (ConcurrencyConflictException)
        {
            return ErrorResult(409, "slot_already_claimed");
        }
        catch (DbUpdateConcurrencyException)
        {
            return ErrorResult(409, "version_conflict");
        }
        catch (DbUpdateException ex) when (IsConflictDbException(ex))
        {
            dbContext.ChangeTracker.Clear();
            var raceIdem = await FindIdempotencyRecordAsync(actorKey, operation, idempotencyKey, cancellationToken);
            if (raceIdem is not null)
                return await TryReplayIdempotencyAsync(scope, raceIdem, IdempotencyOperationKind.Reschedule, requestHash, correlationId, cancellationToken);

            return ErrorResult(409, "slot_already_claimed");
        }
        catch (SqlException ex) when (IsConflictSqlNumber(ex.Number))
        {
            return ErrorResult(409, "slot_already_claimed");
        }
    }

    public async Task<SchedulingOperationResult> CancelAppointmentAsync(
        ClaimsPrincipal user,
        Guid appointmentId,
        CancelAppointmentRequest request,
        string idempotencyKey,
        string correlationId,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(idempotencyKey))
            return ErrorResult(400, "missing_idempotency_key");

        if (request.ExpectedVersion < 1 || string.IsNullOrWhiteSpace(request.ReasonCode))
            return ErrorResult(400, "invalid_cancel_request");

        var scope = await scopeAuth.ResolveAsync(user, cancellationToken);
        if (!scope.IsAuthenticated || scope.Principal is null)
            return ErrorResult(401, "unauthorized");

        var callerPrincipalId = scope.Principal.Id;
        var actorKey = BuildActorKey(callerPrincipalId);
        var operation = $"CancelAppointment:{appointmentId:N}";
        var requestHash = ComputeCancelRequestHash(appointmentId, request);

        var fastIdem = await FindIdempotencyRecordAsync(actorKey, operation, idempotencyKey, cancellationToken);
        if (fastIdem is not null)
            return await TryReplayIdempotencyAsync(scope, fastIdem, IdempotencyOperationKind.Cancel, requestHash, correlationId, cancellationToken);

        var precheck = await dbContext.Appointments
            .AsNoTracking()
            .Where(a => a.Id == appointmentId)
            .Select(a => new { a.Id, a.ClinicId, a.DentistId, a.PatientIdentityId })
            .FirstOrDefaultAsync(cancellationToken);

        if (precheck is null || !IsOwnerOrClinicReceptionist(scope, precheck.ClinicId, precheck.PatientIdentityId))
        {
            await WriteDeniedAuditAsync(precheck?.ClinicId, callerPrincipalId, "AppointmentCancel", "Appointment", appointmentId.ToString(), "Unauthorized or missing appointment", correlationId, cancellationToken);
            return ErrorResult(404, "not_found");
        }

        if (!HasActiveCapability(scope, precheck.ClinicId, ClinicCapability.Receptionist)
            && await HasRevokedGrantOnlyAsync(precheck.ClinicId, precheck.PatientIdentityId, cancellationToken))
        {
            await WriteDeniedAuditAsync(precheck.ClinicId, callerPrincipalId, "AppointmentCancel", "ClinicPatientGrant", precheck.PatientIdentityId.ToString(), "Clinic patient grant revoked", correlationId, cancellationToken);
            return ErrorResult(403, "forbidden");
        }

        try
        {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);

        await AcquireAppLockAsync(transaction, BuildSlotLockResource(precheck.ClinicId, precheck.DentistId), cancellationToken);

        var existingIdem = await FindIdempotencyRecordAsync(actorKey, operation, idempotencyKey, cancellationToken);
        if (existingIdem is not null)
        {
            await transaction.RollbackAsync(cancellationToken);
            return await TryReplayIdempotencyAsync(scope, existingIdem, IdempotencyOperationKind.Cancel, requestHash, correlationId, cancellationToken);
        }

        var appointment = await dbContext.Appointments
            .FirstOrDefaultAsync(a => a.Id == appointmentId, cancellationToken);

        if (appointment is null)
        {
            await transaction.RollbackAsync(cancellationToken);
            return ErrorResult(404, "not_found");
        }

        if (appointment.Status != AppointmentStatus.Booked)
        {
            await transaction.RollbackAsync(cancellationToken);
            return ErrorResult(409, "invalid_appointment_status");
        }

        if (appointment.Version != request.ExpectedVersion)
        {
            await transaction.RollbackAsync(cancellationToken);
            return ErrorResult(409, "version_conflict");
        }

        var utcNow = DateTimeOffset.UtcNow;
        var priorVersion = appointment.Version;
        var nextVersion = priorVersion + 1;
        var reasonCode = NormalizeReasonCode(request.ReasonCode) ?? "CANCELLED";

        appointment.Status = AppointmentStatus.Cancelled;
        appointment.Version = nextVersion;
        appointment.ReasonCode = reasonCode;
        appointment.UpdatedAtUtc = utcNow;

        var activeClaims = await dbContext.SlotClaims
            .Where(c => c.AppointmentId == appointment.Id && c.IsActive)
            .ToListAsync(cancellationToken);

        foreach (var claim in activeClaims)
        {
            claim.IsActive = false;
        }

        dbContext.AppointmentEvents.Add(new AppointmentEvent
        {
            AppointmentId = appointment.Id,
            ClinicId = appointment.ClinicId,
            EventType = "Cancelled",
            FromStatus = nameof(AppointmentStatus.Booked),
            ToStatus = nameof(AppointmentStatus.Cancelled),
            PriorStartUtc = appointment.StartUtc,
            PriorEndUtc = appointment.EndUtc,
            PriorVersion = priorVersion,
            NewStartUtc = appointment.StartUtc,
            NewEndUtc = appointment.EndUtc,
            NewVersion = nextVersion,
            ReasonCode = reasonCode,
            ActorPrincipalId = callerPrincipalId,
            OccurredAtUtc = utcNow
        });

        await dbContext.SaveChangesAsync(cancellationToken);

        var dto = await LoadAppointmentDtoAsync(appointment.Id, cancellationToken);
        var jsonBody = JsonSerializer.Serialize(dto, JsonOptions);

        dbContext.IdempotencyRecords.Add(new IdempotencyRecord
        {
            Id = Guid.NewGuid(),
            ActorKey = actorKey,
            Operation = operation,
            IdempotencyKey = idempotencyKey.Trim(),
            RequestHash = requestHash,
            ResourceId = appointment.Id.ToString(),
            ResponseStatusCode = 200,
            ResponseBodyJson = jsonBody,
            CreatedAtUtc = utcNow
        });
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        await auditWriter.WriteAsync(new AuditEntry(
            appointment.ClinicId,
            callerPrincipalId,
            "AppointmentCancelled",
            "Appointment",
            appointment.Id.ToString(),
            "Success",
            $"Cancelled appointment at version {nextVersion}",
            correlationId), cancellationToken);

        return new SchedulingOperationResult(200, jsonBody, dto);
        }
        catch (ConcurrencyConflictException)
        {
            return ErrorResult(409, "version_conflict");
        }
        catch (DbUpdateConcurrencyException)
        {
            return ErrorResult(409, "version_conflict");
        }
        catch (DbUpdateException ex) when (IsConflictDbException(ex))
        {
            dbContext.ChangeTracker.Clear();
            var raceIdem = await FindIdempotencyRecordAsync(actorKey, operation, idempotencyKey, cancellationToken);
            if (raceIdem is not null)
                return await TryReplayIdempotencyAsync(scope, raceIdem, IdempotencyOperationKind.Cancel, requestHash, correlationId, cancellationToken);

            return ErrorResult(409, "version_conflict");
        }
        catch (SqlException ex) when (IsConflictSqlNumber(ex.Number))
        {
            return ErrorResult(409, "version_conflict");
        }
    }

    public async Task<SchedulingOperationResult> CheckInAppointmentAsync(
        ClaimsPrincipal user,
        Guid appointmentId,
        CheckInAppointmentRequest request,
        string idempotencyKey,
        string correlationId,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(idempotencyKey))
            return ErrorResult(400, "missing_idempotency_key");

        if (request.ExpectedVersion < 1)
            return ErrorResult(400, "invalid_checkin_request");

        var scope = await scopeAuth.ResolveAsync(user, cancellationToken);
        if (!scope.IsAuthenticated || scope.Principal is null)
            return ErrorResult(401, "unauthorized");

        var callerPrincipalId = scope.Principal.Id;
        var actorKey = BuildActorKey(callerPrincipalId);
        var operation = $"CheckInAppointment:{appointmentId:N}";
        var requestHash = ComputeCheckInRequestHash(appointmentId, request);

        var fastIdem = await FindIdempotencyRecordAsync(actorKey, operation, idempotencyKey, cancellationToken);
        if (fastIdem is not null)
            return await TryReplayIdempotencyAsync(scope, fastIdem, IdempotencyOperationKind.CheckIn, requestHash, correlationId, cancellationToken);

        var precheck = await dbContext.Appointments
            .AsNoTracking()
            .Where(a => a.Id == appointmentId)
            .Select(a => new { a.Id, a.ClinicId, a.DentistId })
            .FirstOrDefaultAsync(cancellationToken);

        if (precheck is null || !HasActiveCapability(scope, precheck.ClinicId, ClinicCapability.Receptionist))
        {
            await WriteDeniedAuditAsync(precheck?.ClinicId, callerPrincipalId, "AppointmentCheckIn", "Appointment", appointmentId.ToString(), "Caller lacks Receptionist scope for appointment clinic", correlationId, cancellationToken);
            return ErrorResult(404, "not_found");
        }

        try
        {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);

        await AcquireAppLockAsync(transaction, BuildSlotLockResource(precheck.ClinicId, precheck.DentistId), cancellationToken);

        var existingIdem = await FindIdempotencyRecordAsync(actorKey, operation, idempotencyKey, cancellationToken);
        if (existingIdem is not null)
        {
            await transaction.RollbackAsync(cancellationToken);
            return await TryReplayIdempotencyAsync(scope, existingIdem, IdempotencyOperationKind.CheckIn, requestHash, correlationId, cancellationToken);
        }

        var appointment = await dbContext.Appointments
            .FirstOrDefaultAsync(a => a.Id == appointmentId, cancellationToken);

        if (appointment is null)
        {
            await transaction.RollbackAsync(cancellationToken);
            return ErrorResult(404, "not_found");
        }

        if (appointment.Status != AppointmentStatus.Booked)
        {
            await transaction.RollbackAsync(cancellationToken);
            return ErrorResult(409, "invalid_appointment_status");
        }

        if (appointment.Version != request.ExpectedVersion)
        {
            await transaction.RollbackAsync(cancellationToken);
            return ErrorResult(409, "version_conflict");
        }

        var utcNow = DateTimeOffset.UtcNow;
        var priorVersion = appointment.Version;
        var nextVersion = priorVersion + 1;

        appointment.Status = AppointmentStatus.CheckedIn;
        appointment.Version = nextVersion;
        appointment.UpdatedAtUtc = utcNow;

        dbContext.AppointmentEvents.Add(new AppointmentEvent
        {
            AppointmentId = appointment.Id,
            ClinicId = appointment.ClinicId,
            EventType = "CheckedIn",
            FromStatus = nameof(AppointmentStatus.Booked),
            ToStatus = nameof(AppointmentStatus.CheckedIn),
            PriorStartUtc = appointment.StartUtc,
            PriorEndUtc = appointment.EndUtc,
            PriorVersion = priorVersion,
            NewStartUtc = appointment.StartUtc,
            NewEndUtc = appointment.EndUtc,
            NewVersion = nextVersion,
            ActorPrincipalId = callerPrincipalId,
            OccurredAtUtc = utcNow
        });

        await dbContext.SaveChangesAsync(cancellationToken);

        var dto = await LoadAppointmentDtoAsync(appointment.Id, cancellationToken);
        var jsonBody = JsonSerializer.Serialize(dto, JsonOptions);

        dbContext.IdempotencyRecords.Add(new IdempotencyRecord
        {
            Id = Guid.NewGuid(),
            ActorKey = actorKey,
            Operation = operation,
            IdempotencyKey = idempotencyKey.Trim(),
            RequestHash = requestHash,
            ResourceId = appointment.Id.ToString(),
            ResponseStatusCode = 200,
            ResponseBodyJson = jsonBody,
            CreatedAtUtc = utcNow
        });
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        await auditWriter.WriteAsync(new AuditEntry(
            appointment.ClinicId,
            callerPrincipalId,
            "AppointmentCheckedIn",
            "Appointment",
            appointment.Id.ToString(),
            "Success",
            $"Checked in appointment at version {nextVersion}",
            correlationId), cancellationToken);

        return new SchedulingOperationResult(200, jsonBody, dto);
        }
        catch (ConcurrencyConflictException)
        {
            return ErrorResult(409, "version_conflict");
        }
        catch (DbUpdateConcurrencyException)
        {
            return ErrorResult(409, "version_conflict");
        }
        catch (DbUpdateException ex) when (IsConflictDbException(ex))
        {
            dbContext.ChangeTracker.Clear();
            var raceIdem = await FindIdempotencyRecordAsync(actorKey, operation, idempotencyKey, cancellationToken);
            if (raceIdem is not null)
                return await TryReplayIdempotencyAsync(scope, raceIdem, IdempotencyOperationKind.CheckIn, requestHash, correlationId, cancellationToken);

            return ErrorResult(409, "version_conflict");
        }
        catch (SqlException ex) when (IsConflictSqlNumber(ex.Number))
        {
            return ErrorResult(409, "version_conflict");
        }
    }

    public async Task<(int StatusCode, AppointmentDto? Appointment, string? ErrorCode)> GetAppointmentAsync(
        ClaimsPrincipal user,
        Guid appointmentId,
        string correlationId,
        CancellationToken cancellationToken)
    {
        var scope = await scopeAuth.ResolveAsync(user, cancellationToken);
        if (!scope.IsAuthenticated || scope.Principal is null)
            return (401, null, "unauthorized");

        var meta = await dbContext.Appointments
            .AsNoTracking()
            .Where(a => a.Id == appointmentId)
            .Select(a => new { a.Id, a.ClinicId, a.PatientIdentityId })
            .FirstOrDefaultAsync(cancellationToken);

        if (meta is null || !IsOwnerOrClinicReceptionist(scope, meta.ClinicId, meta.PatientIdentityId))
        {
            await WriteDeniedAuditAsync(meta?.ClinicId, scope.Principal.Id, "AppointmentRead", "Appointment", appointmentId.ToString(), "Unauthorized or missing appointment", correlationId, cancellationToken);
            return (404, null, "not_found");
        }

        var dto = await LoadAppointmentDtoAsync(appointmentId, cancellationToken);
        return (200, dto, null);
    }

    public async Task<(int StatusCode, IReadOnlyList<AppointmentDto>? Appointments, string? ErrorCode)> GetMyAppointmentsAsync(
        ClaimsPrincipal user,
        CancellationToken cancellationToken)
    {
        var scope = await scopeAuth.ResolveAsync(user, cancellationToken);
        if (!scope.IsAuthenticated || scope.Principal is null)
            return (401, null, "unauthorized");

        if (scope.PatientIdentity is null)
            return (403, null, "forbidden");

        var appointmentIds = await dbContext.Appointments
            .AsNoTracking()
            .Where(a => a.PatientIdentityId == scope.PatientIdentity.PatientIdentityId)
            .OrderBy(a => a.StartUtc)
            .Select(a => a.Id)
            .ToListAsync(cancellationToken);

        var list = await LoadAppointmentDtosAsync(appointmentIds, cancellationToken);
        return (200, list, null);
    }

    public async Task<(int StatusCode, ReceptionQueueResponse? Queue, string? ErrorCode)> GetReceptionQueueAsync(
        ClaimsPrincipal user,
        int clinicId,
        DateOnly? date,
        string correlationId,
        CancellationToken cancellationToken)
    {
        var auth = await scopeAuth.AuthorizeClinicStaffAsync(
            user,
            clinicId,
            [ClinicCapability.Receptionist],
            "ReceptionQueueRead",
            "Clinic",
            clinicId.ToString(),
            correlationId,
            cancellationToken);

        if (!auth.IsAuthorized)
            return (auth.StatusCode, null, "forbidden");

        var clinic = await dbContext.Clinics
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == clinicId && c.IsActive, cancellationToken);

        if (clinic is null)
            return (404, null, "not_found");

        var targetDate = date ?? SlotScheduleHelper.GetLocalDate(DateTimeOffset.UtcNow, clinic.Timezone);
        var (dayStartUtc, dayEndUtc) = SlotScheduleHelper.GetUtcDayBounds(targetDate, clinic.Timezone);

        var rows = await dbContext.Appointments
            .AsNoTracking()
            .Where(a => a.ClinicId == clinicId && a.StartUtc >= dayStartUtc && a.StartUtc < dayEndUtc)
            .OrderBy(a => a.StartUtc)
            .ThenBy(a => a.CreatedAtUtc)
            .ThenBy(a => a.Id)
            .Select(a => new
            {
                a.Id,
                a.DentistId,
                DentistName = a.Dentist!.Principal!.DisplayName,
                a.PatientIdentityId,
                PatientName = a.PatientIdentity!.FullName,
                a.StartUtc,
                a.EndUtc,
                Status = a.Status.ToString(),
                a.Version,
                a.ReasonCode,
                a.RescheduledFromStartUtc,
                a.RescheduledFromEndUtc,
                a.RescheduledFromVersion
            })
            .ToListAsync(cancellationToken);

        var ids = rows.Select(r => r.Id).ToList();
        var eventsByAppointment = await LoadEventsByAppointmentAsync(ids, cancellationToken);

        var items = rows.Select(r => new ReceptionQueueItemDto(
            r.Id,
            r.DentistId,
            r.DentistName,
            r.PatientIdentityId,
            r.PatientName,
            r.StartUtc,
            r.EndUtc,
            SlotScheduleHelper.FormatLocalIso(r.StartUtc, clinic.Timezone),
            SlotScheduleHelper.FormatLocalIso(r.EndUtc, clinic.Timezone),
            r.Status,
            r.Version,
            r.ReasonCode,
            r.RescheduledFromStartUtc,
            r.RescheduledFromEndUtc,
            r.RescheduledFromVersion,
            eventsByAppointment.GetValueOrDefault(r.Id, []))).ToList();

        return (200, new ReceptionQueueResponse(
            clinic.Id,
            clinic.Code,
            clinic.Name,
            clinic.Timezone,
            targetDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            items), null);
    }

    public async Task<(int StatusCode, IReadOnlyList<ClinicPatientSummaryDto>? Patients, string? ErrorCode)> GetClinicPatientsForReceptionAsync(
        ClaimsPrincipal user,
        int clinicId,
        string correlationId,
        CancellationToken cancellationToken)
    {
        var auth = await scopeAuth.AuthorizeClinicStaffAsync(
            user,
            clinicId,
            [ClinicCapability.Receptionist],
            "ReceptionPatientList",
            "Clinic",
            clinicId.ToString(),
            correlationId,
            cancellationToken);

        if (!auth.IsAuthorized)
            return (auth.StatusCode, null, "forbidden");

        var patients = await dbContext.ClinicPatientGrants
            .AsNoTracking()
            .Where(g => g.ClinicId == clinicId
                && g.Status == ClinicPatientGrantStatus.Active
                && g.RevokedAtUtc == null)
            .OrderBy(g => g.PatientIdentity!.FullName)
            .Select(g => new ClinicPatientSummaryDto(
                g.PatientIdentityId,
                g.PatientIdentity!.FullName,
                g.PatientIdentity.NormalizedLogin,
                g.Status.ToString()))
            .ToListAsync(cancellationToken);

        return (200, patients, null);
    }

    private async Task<AppointmentDto> LoadAppointmentDtoAsync(Guid appointmentId, CancellationToken cancellationToken)
    {
        var list = await LoadAppointmentDtosAsync([appointmentId], cancellationToken);
        return list[0];
    }

    private async Task<IReadOnlyList<AppointmentDto>> LoadAppointmentDtosAsync(
        IReadOnlyList<Guid> appointmentIds,
        CancellationToken cancellationToken)
    {
        if (appointmentIds.Count == 0)
            return [];

        var rows = await dbContext.Appointments
            .AsNoTracking()
            .Where(a => appointmentIds.Contains(a.Id))
            .OrderBy(a => a.StartUtc)
            .Select(a => new
            {
                a.Id,
                a.ClinicId,
                ClinicCode = a.Clinic!.Code,
                ClinicName = a.Clinic.Name,
                LocalTimezone = a.Clinic.Timezone,
                a.DentistId,
                DentistName = a.Dentist!.Principal!.DisplayName,
                a.PatientIdentityId,
                PatientName = a.PatientIdentity!.FullName,
                a.StartUtc,
                a.EndUtc,
                Status = a.Status.ToString(),
                a.Version,
                a.ReasonCode,
                a.RescheduledFromAppointmentId,
                a.RescheduledFromStartUtc,
                a.RescheduledFromEndUtc,
                a.RescheduledFromVersion,
                a.CreatedAtUtc,
                a.UpdatedAtUtc
            })
            .ToListAsync(cancellationToken);

        var eventsByAppointment = await LoadEventsByAppointmentAsync(appointmentIds, cancellationToken);

        return rows.Select(a => new AppointmentDto(
            a.Id,
            a.ClinicId,
            a.ClinicCode,
            a.ClinicName,
            a.LocalTimezone,
            a.DentistId,
            a.DentistName,
            a.PatientIdentityId,
            a.PatientName,
            a.StartUtc,
            a.EndUtc,
            SlotScheduleHelper.FormatLocalIso(a.StartUtc, a.LocalTimezone),
            SlotScheduleHelper.FormatLocalIso(a.EndUtc, a.LocalTimezone),
            a.Status,
            a.Version,
            a.ReasonCode,
            a.RescheduledFromAppointmentId,
            a.RescheduledFromStartUtc,
            a.RescheduledFromEndUtc,
            a.RescheduledFromVersion,
            a.CreatedAtUtc,
            a.UpdatedAtUtc,
            eventsByAppointment.GetValueOrDefault(a.Id, []))).ToList();
    }

    private async Task<Dictionary<Guid, IReadOnlyList<AppointmentEventDto>>> LoadEventsByAppointmentAsync(
        IReadOnlyList<Guid> appointmentIds,
        CancellationToken cancellationToken)
    {
        if (appointmentIds.Count == 0)
            return [];

        var events = await dbContext.AppointmentEvents
            .AsNoTracking()
            .Where(e => appointmentIds.Contains(e.AppointmentId))
            .OrderBy(e => e.Id)
            .Select(e => new
            {
                e.AppointmentId,
                Dto = new AppointmentEventDto(
                    e.Id,
                    e.EventType,
                    e.FromStatus,
                    e.ToStatus,
                    e.PriorStartUtc,
                    e.PriorEndUtc,
                    e.PriorVersion,
                    e.NewStartUtc,
                    e.NewEndUtc,
                    e.NewVersion,
                    e.ReasonCode,
                    e.OccurredAtUtc)
            })
            .ToListAsync(cancellationToken);

        return events
            .GroupBy(e => e.AppointmentId)
            .ToDictionary(
                g => g.Key,
                g => (IReadOnlyList<AppointmentEventDto>)g.Select(x => x.Dto).ToList());
    }

    private async Task<IdempotencyRecord?> FindIdempotencyRecordAsync(
        string actorKey,
        string operation,
        string idempotencyKey,
        CancellationToken cancellationToken)
    {
        var key = idempotencyKey.Trim();
        return await dbContext.IdempotencyRecords
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.ActorKey == actorKey && r.Operation == operation && r.IdempotencyKey == key, cancellationToken);
    }

    private async Task<SchedulingOperationResult> TryReplayIdempotencyAsync(
        ScopeResolutionResult scope,
        IdempotencyRecord record,
        IdempotencyOperationKind operationKind,
        string requestHash,
        string correlationId,
        CancellationToken cancellationToken)
    {
        var callerPrincipalId = scope.Principal!.Id;

        if (!Guid.TryParse(record.ResourceId, out var appointmentId))
        {
            await WriteDeniedAuditAsync(null, callerPrincipalId, "IdempotencyReplay", "Appointment", record.ResourceId, "Invalid stored idempotency resource id", correlationId, cancellationToken);
            return ErrorResult(404, "not_found");
        }

        var storedAppointment = await dbContext.Appointments
            .AsNoTracking()
            .Where(a => a.Id == appointmentId)
            .Select(a => new { a.Id, a.ClinicId, a.PatientIdentityId })
            .FirstOrDefaultAsync(cancellationToken);

        if (storedAppointment is null)
        {
            await WriteDeniedAuditAsync(null, callerPrincipalId, "IdempotencyReplay", "Appointment", appointmentId.ToString(), "Stored appointment missing on replay", correlationId, cancellationToken);
            return ErrorResult(404, "not_found");
        }

        var isClinicReceptionist = HasActiveCapability(scope, storedAppointment.ClinicId, ClinicCapability.Receptionist);
        if (operationKind == IdempotencyOperationKind.CheckIn)
        {
            if (!isClinicReceptionist)
            {
                await WriteDeniedAuditAsync(storedAppointment.ClinicId, callerPrincipalId, "IdempotencyReplay", "Appointment", appointmentId.ToString(), "Caller lacks active Receptionist capability on replay", correlationId, cancellationToken);
                return ErrorResult(404, "not_found");
            }
        }
        else if (!isClinicReceptionist)
        {
            if (scope.PatientIdentity is null || scope.PatientIdentity.PatientIdentityId != storedAppointment.PatientIdentityId)
            {
                await WriteDeniedAuditAsync(storedAppointment.ClinicId, callerPrincipalId, "IdempotencyReplay", "Appointment", appointmentId.ToString(), "Caller lacks authorization over stored appointment on replay", correlationId, cancellationToken);
                return ErrorResult(404, "not_found");
            }

            if (!await HasActivePatientGrantAsync(storedAppointment.ClinicId, storedAppointment.PatientIdentityId, cancellationToken))
            {
                await WriteDeniedAuditAsync(storedAppointment.ClinicId, callerPrincipalId, "IdempotencyReplay", "ClinicPatientGrant", storedAppointment.PatientIdentityId.ToString(), "Clinic patient grant missing or revoked on replay", correlationId, cancellationToken);
                return ErrorResult(403, "forbidden");
            }
        }

        if (string.IsNullOrWhiteSpace(record.RequestHash)
            || record.RequestHash.Length != requestHash.Length
            || !CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(record.RequestHash),
                Encoding.UTF8.GetBytes(requestHash)))
        {
            await WriteDeniedAuditAsync(storedAppointment.ClinicId, callerPrincipalId, "IdempotencyReplay", "IdempotencyRecord", record.Id.ToString(), "Idempotency request payload hash mismatch", correlationId, cancellationToken);
            return ErrorResult(409, "idempotency_payload_mismatch");
        }

        return ReplayResult(record);
    }

    private Task<bool> HasActivePatientGrantAsync(
        int clinicId,
        Guid patientIdentityId,
        CancellationToken cancellationToken) =>
        dbContext.ClinicPatientGrants
            .AsNoTracking()
            .AnyAsync(g => g.ClinicId == clinicId
                && g.PatientIdentityId == patientIdentityId
                && g.Status == ClinicPatientGrantStatus.Active
                && g.RevokedAtUtc == null
                && g.Clinic!.IsActive, cancellationToken);

    private async Task<bool> HasRevokedGrantOnlyAsync(
        int clinicId,
        Guid patientIdentityId,
        CancellationToken cancellationToken)
    {
        var hasRevoked = await dbContext.ClinicPatientGrants
            .AsNoTracking()
            .AnyAsync(g => g.ClinicId == clinicId
                && g.PatientIdentityId == patientIdentityId
                && (g.Status != ClinicPatientGrantStatus.Active || g.RevokedAtUtc != null), cancellationToken);

        if (!hasRevoked)
            return false;

        return !await HasActivePatientGrantAsync(clinicId, patientIdentityId, cancellationToken);
    }

    private static string ComputeBookRequestHash(BookAppointmentRequest request) =>
        ComputeCanonicalRequestHash(
            "BookAppointment",
            request.ClinicId.ToString(CultureInfo.InvariantCulture),
            request.DentistId.ToString("N"),
            request.StartUtc.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture),
            request.EndUtc.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture),
            request.PatientIdentityId?.ToString("N"),
            NormalizeReasonCode(request.ReasonCode));

    private static string ComputeRescheduleRequestHash(Guid appointmentId, RescheduleAppointmentRequest request) =>
        ComputeCanonicalRequestHash(
            "RescheduleAppointment",
            appointmentId.ToString("N"),
            request.ExpectedVersion.ToString(CultureInfo.InvariantCulture),
            request.DentistId?.ToString("N"),
            request.StartUtc.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture),
            request.EndUtc.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture),
            NormalizeReasonCode(request.ReasonCode));

    private static string ComputeCancelRequestHash(Guid appointmentId, CancelAppointmentRequest request) =>
        ComputeCanonicalRequestHash(
            "CancelAppointment",
            appointmentId.ToString("N"),
            request.ExpectedVersion.ToString(CultureInfo.InvariantCulture),
            NormalizeReasonCode(request.ReasonCode));

    private static string ComputeCheckInRequestHash(Guid appointmentId, CheckInAppointmentRequest request) =>
        ComputeCanonicalRequestHash(
            "CheckInAppointment",
            appointmentId.ToString("N"),
            request.ExpectedVersion.ToString(CultureInfo.InvariantCulture));

    private static string ComputeCanonicalRequestHash(params string?[] parts)
    {
        var canonical = JsonSerializer.Serialize(parts);
        var digest = SHA256.HashData(Encoding.UTF8.GetBytes(canonical));
        return Convert.ToHexStringLower(digest);
    }

    private enum IdempotencyOperationKind
    {
        Book,
        Reschedule,
        Cancel,
        CheckIn
    }

    private async Task AcquireAppLockAsync(
        IDbContextTransaction transaction,
        string lockResource,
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
        param.Value = lockResource;
        command.Parameters.Add(param);

        var resultObj = await command.ExecuteScalarAsync(cancellationToken);
        var resultCode = Convert.ToInt32(resultObj, CultureInfo.InvariantCulture);
        if (resultCode is -1 or -3)
            throw new ConcurrencyConflictException($"SQL application lock conflict for '{lockResource}' (code {resultCode}).");
        if (resultCode < 0)
            throw new InvalidOperationException($"Failed to acquire SQL application lock '{lockResource}' (code {resultCode}).");
    }

    private Task WriteDeniedAuditAsync(
        int? clinicId,
        Guid principalId,
        string action,
        string resourceType,
        string resourceId,
        string reason,
        string correlationId,
        CancellationToken cancellationToken)
    {
        return auditWriter.WriteAsync(new AuditEntry(
            clinicId,
            principalId,
            action,
            resourceType,
            resourceId,
            "Denied",
            reason,
            correlationId), cancellationToken);
    }

    private static bool HasActiveCapability(ScopeResolutionResult scope, int clinicId, ClinicCapability capability) =>
        scope.Memberships.Any(m =>
            m.ClinicId == clinicId
            && string.Equals(m.Capability, capability.ToString(), StringComparison.Ordinal));

    private static bool IsOwnerOrClinicReceptionist(ScopeResolutionResult scope, int clinicId, Guid patientIdentityId)
    {
        if (HasActiveCapability(scope, clinicId, ClinicCapability.Receptionist))
            return true;

        return scope.PatientIdentity is not null
            && scope.PatientIdentity.PatientIdentityId == patientIdentityId;
    }

    private static string BuildActorKey(Guid principalId) => $"principal:{principalId:N}";

    private static string BuildSlotLockResource(int clinicId, Guid dentistId) => $"p02:slot:{clinicId}:{dentistId:N}";

    private static IEnumerable<Guid> GetOrderedLockIds(Guid first, Guid second) =>
        first == second
            ? [first]
            : first.CompareTo(second) < 0 ? [first, second] : [second, first];

    private static string? NormalizeReasonCode(string? reasonCode)
    {
        if (string.IsNullOrWhiteSpace(reasonCode))
            return null;

        var trimmed = reasonCode.Trim();
        return trimmed.Length <= 64 ? trimmed : trimmed[..64];
    }

    private static bool IsConflictDbException(DbUpdateException ex) =>
        ex.InnerException is SqlException sqlEx && IsConflictSqlNumber(sqlEx.Number);

    private static bool IsConflictSqlNumber(int number) =>
        number is 2601 or 2627 or 1205 or 1222;

    private sealed class ConcurrencyConflictException(string message) : Exception(message);

    private static SchedulingOperationResult ErrorResult(int statusCode, string errorCode) =>
        new(statusCode, JsonSerializer.Serialize(new { error = errorCode }, JsonOptions));

    private static SchedulingOperationResult ReplayResult(IdempotencyRecord record)
    {
        AppointmentDto? dto = null;
        if (record.ResponseStatusCode is >= 200 and < 300)
        {
            dto = JsonSerializer.Deserialize<AppointmentDto>(record.ResponseBodyJson, JsonOptions);
        }

        return new SchedulingOperationResult(record.ResponseStatusCode, record.ResponseBodyJson, dto);
    }
}
