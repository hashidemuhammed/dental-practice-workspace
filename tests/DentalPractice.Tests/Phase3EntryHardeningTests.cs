using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using DentalPractice.Api;
using DentalPractice.Application;
using DentalPractice.Domain;
using DentalPractice.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace DentalPractice.Tests;

public sealed class Phase3EntryHardeningTests(DentalPracticeApiFactory factory)
    : IClassFixture<DentalPracticeApiFactory>
{
    private readonly DentalPracticeApiFactory _factory = factory;

    [Fact]
    public void JwtOptions_MissingBlankOrShortKey_FailsClosedEvenInSyntheticOnlyMode()
    {
        var originalEnvKey = Environment.GetEnvironmentVariable("JWT_SIGNING_KEY");
        try
        {
            Environment.SetEnvironmentVariable("JWT_SIGNING_KEY", null);

            var unsetEx = Assert.Throws<InvalidOperationException>(() =>
                new JwtOptions { SigningKey = string.Empty }.ResolveSecurityKey());
            Assert.Contains("not configured", unsetEx.Message, StringComparison.OrdinalIgnoreCase);

            var blankEx = Assert.Throws<InvalidOperationException>(() =>
                new JwtOptions { SigningKey = "   \t  " }.ResolveSecurityKey());
            Assert.Contains("not configured", blankEx.Message, StringComparison.OrdinalIgnoreCase);

            const string shortSecret = "too-short-secret-under-32";
            var shortEx = Assert.Throws<InvalidOperationException>(() =>
                new JwtOptions { SigningKey = shortSecret }.ResolveSecurityKey());
            Assert.Contains("32 UTF-8 bytes", shortEx.Message, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(shortSecret, shortEx.Message, StringComparison.Ordinal);

            var validKey = new JwtOptions
            {
                SigningKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            }.ResolveSecurityKey();
            Assert.True(validKey.KeySize >= 256);
        }
        finally
        {
            Environment.SetEnvironmentVariable("JWT_SIGNING_KEY", originalEnvKey);
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("under-32-bytes-key")]
    public void ApiHost_StartupWithMissingOrShortJwtSigningKey_FailsClosed(string configuredKey)
    {
        var originalEnvKey = Environment.GetEnvironmentVariable("JWT_SIGNING_KEY");
        try
        {
            Environment.SetEnvironmentVariable("JWT_SIGNING_KEY", null);

            using var badFactory = new InvalidJwtSigningKeyFactory(_factory.ConnectionString, configuredKey);
            var ex = Assert.Throws<InvalidOperationException>(() => badFactory.CreateClient());
            Assert.Contains("JWT signing key", ex.Message, StringComparison.OrdinalIgnoreCase);
            if (!string.IsNullOrWhiteSpace(configuredKey))
            {
                Assert.DoesNotContain(configuredKey, ex.Message, StringComparison.Ordinal);
            }
        }
        finally
        {
            Environment.SetEnvironmentVariable("JWT_SIGNING_KEY", originalEnvKey);
        }
    }

    [Fact]
    public async Task P02_GAP005_ExactRetries_ReturnOriginalResponseWithoutDuplicates()
    {
        var (patientClient, _) = await RegisterAndLoginPatientAsync("gap5.retry");
        using var receptionClient = _factory.CreateClient();
        using (patientClient)
        {
            const string targetDate = "2026-12-21";
            var slotsResp = await patientClient.GetFromJsonAsync<AvailableSlotsResponse>($"/api/v1/clinics/1/available-slots?date={targetDate}");
            Assert.NotNull(slotsResp);
            var dentistId = slotsResp.Slots[0].DentistId;
            var slots = slotsResp.Slots.Where(s => s.DentistId == dentistId).Take(3).ToList();
            Assert.Equal(3, slots.Count);

            // 1. Exact retry on BookAppointment
            var bookKey = $"gap5-book-{Guid.NewGuid():N}";
            var bookReq = new BookAppointmentRequest(1, dentistId, slots[0].StartUtc, slots[0].EndUtc, null, "ROUTINE_EXAM");
            var bookFirst = await SendIdempotentAsync(HttpMethod.Post, "/api/v1/appointments", patientClient, bookKey, bookReq);
            var bookRetry = await SendIdempotentAsync(HttpMethod.Post, "/api/v1/appointments", patientClient, bookKey, bookReq);
            Assert.Equal(HttpStatusCode.Created, bookFirst.StatusCode);
            Assert.Equal(HttpStatusCode.Created, bookRetry.StatusCode);
            Assert.Equal(bookFirst.Body, bookRetry.Body);

            var appt1 = JsonSerializer.Deserialize<AppointmentDto>(bookFirst.Body, new JsonSerializerOptions(JsonSerializerDefaults.Web));
            Assert.NotNull(appt1);

            // 2. Exact retry on RescheduleAppointment
            var reschedKey = $"gap5-resched-{Guid.NewGuid():N}";
            var reschedReq = new RescheduleAppointmentRequest(appt1.Version, slots[1].StartUtc, slots[1].EndUtc, "PATIENT_RESCHEDULE");
            var reschedFirst = await SendIdempotentAsync(HttpMethod.Post, $"/api/v1/appointments/{appt1.Id}/reschedule", patientClient, reschedKey, reschedReq);
            var reschedRetry = await SendIdempotentAsync(HttpMethod.Post, $"/api/v1/appointments/{appt1.Id}/reschedule", patientClient, reschedKey, reschedReq);
            Assert.Equal(HttpStatusCode.OK, reschedFirst.StatusCode);
            Assert.Equal(HttpStatusCode.OK, reschedRetry.StatusCode);
            Assert.Equal(reschedFirst.Body, reschedRetry.Body);

            var appt1Resched = JsonSerializer.Deserialize<AppointmentDto>(reschedFirst.Body, new JsonSerializerOptions(JsonSerializerDefaults.Web));
            Assert.NotNull(appt1Resched);
            Assert.Equal(2, appt1Resched.Version);

            // 3. Exact retry on CancelAppointment
            var cancelKey = $"gap5-cancel-{Guid.NewGuid():N}";
            var cancelReq = new CancelAppointmentRequest(appt1Resched.Version, "NO_LONGER_NEEDED");
            var cancelFirst = await SendIdempotentAsync(HttpMethod.Post, $"/api/v1/appointments/{appt1.Id}/cancel", patientClient, cancelKey, cancelReq);
            var cancelRetry = await SendIdempotentAsync(HttpMethod.Post, $"/api/v1/appointments/{appt1.Id}/cancel", patientClient, cancelKey, cancelReq);
            Assert.Equal(HttpStatusCode.OK, cancelFirst.StatusCode);
            Assert.Equal(HttpStatusCode.OK, cancelRetry.StatusCode);
            Assert.Equal(cancelFirst.Body, cancelRetry.Body);

            // 4. Exact retry on CheckInAppointment
            var book2Resp = await SendIdempotentAsync(
                HttpMethod.Post,
                "/api/v1/appointments",
                patientClient,
                $"gap5-book2-{Guid.NewGuid():N}",
                new BookAppointmentRequest(1, dentistId, slots[2].StartUtc, slots[2].EndUtc, null, "CHECKIN_TEST"));
            Assert.Equal(HttpStatusCode.Created, book2Resp.StatusCode);
            var appt2 = JsonSerializer.Deserialize<AppointmentDto>(book2Resp.Body, new JsonSerializerOptions(JsonSerializerDefaults.Web));
            Assert.NotNull(appt2);

            var receptionLogin = await LoginAsync(receptionClient, SyntheticFixtures.ClinicAReceptionistLogin, SyntheticFixtures.DemoPassword);
            receptionClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", receptionLogin.AccessToken);

            var checkInKey = $"gap5-checkin-{Guid.NewGuid():N}";
            var checkInReq = new CheckInAppointmentRequest(appt2.Version);
            var checkInFirst = await SendIdempotentAsync(HttpMethod.Post, $"/api/v1/appointments/{appt2.Id}/check-in", receptionClient, checkInKey, checkInReq);
            var checkInRetry = await SendIdempotentAsync(HttpMethod.Post, $"/api/v1/appointments/{appt2.Id}/check-in", receptionClient, checkInKey, checkInReq);
            Assert.Equal(HttpStatusCode.OK, checkInFirst.StatusCode);
            Assert.Equal(HttpStatusCode.OK, checkInRetry.StatusCode);
            Assert.Equal(checkInFirst.Body, checkInRetry.Body);

            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<DentalPracticeDbContext>();
            var appt1Events = await db.AppointmentEvents.AsNoTracking().Where(e => e.AppointmentId == appt1.Id).ToListAsync();
            Assert.Equal(3, appt1Events.Count);
            Assert.Single(appt1Events, e => e.EventType == "Booked");
            Assert.Single(appt1Events, e => e.EventType == "Rescheduled");
            Assert.Single(appt1Events, e => e.EventType == "Cancelled");

            var appt2Events = await db.AppointmentEvents.AsNoTracking().Where(e => e.AppointmentId == appt2.Id).ToListAsync();
            Assert.Equal(2, appt2Events.Count);
            Assert.Single(appt2Events, e => e.EventType == "CheckedIn");
        }
    }

    [Fact]
    public async Task P02_GAP005_ReusingIdempotencyKeyWithAlteredPayload_Returns409AndLeavesAppointmentIntact()
    {
        var (patientClient, _) = await RegisterAndLoginPatientAsync("gap5.mismatch");
        using var receptionClient = _factory.CreateClient();
        using (patientClient)
        {
            const string targetDate = "2026-12-22";
            var clinic1SlotsResp = await patientClient.GetFromJsonAsync<AvailableSlotsResponse>($"/api/v1/clinics/1/available-slots?date={targetDate}");
            var clinic2SlotsResp = await patientClient.GetFromJsonAsync<AvailableSlotsResponse>($"/api/v1/clinics/2/available-slots?date={targetDate}");
            Assert.NotNull(clinic1SlotsResp);
            Assert.NotNull(clinic2SlotsResp);

            var dentist1Id = clinic1SlotsResp.Slots[0].DentistId;
            var slots = clinic1SlotsResp.Slots.Where(s => s.DentistId == dentist1Id).Take(4).ToList();
            Assert.Equal(4, slots.Count);
            var clinic2Slot = clinic2SlotsResp.Slots[0];

            // BookAppointment mismatch variations
            var bookKey = $"gap5-mm-book-{Guid.NewGuid():N}";
            var bookCreate = await SendIdempotentAsync(
                HttpMethod.Post,
                "/api/v1/appointments",
                patientClient,
                bookKey,
                new BookAppointmentRequest(1, dentist1Id, slots[0].StartUtc, slots[0].EndUtc, null, "INITIAL_REASON"));
            Assert.Equal(HttpStatusCode.Created, bookCreate.StatusCode);
            var appt1 = JsonSerializer.Deserialize<AppointmentDto>(bookCreate.Body, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;

            var bookDiffSlot = await SendIdempotentAsync(
                HttpMethod.Post,
                "/api/v1/appointments",
                patientClient,
                bookKey,
                new BookAppointmentRequest(1, dentist1Id, slots[1].StartUtc, slots[1].EndUtc, null, "INITIAL_REASON"));
            AssertPayloadMismatch(bookDiffSlot);

            var bookDiffReason = await SendIdempotentAsync(
                HttpMethod.Post,
                "/api/v1/appointments",
                patientClient,
                bookKey,
                new BookAppointmentRequest(1, dentist1Id, slots[0].StartUtc, slots[0].EndUtc, null, "ALTERED_REASON"));
            AssertPayloadMismatch(bookDiffReason);

            var bookDiffDentist = await SendIdempotentAsync(
                HttpMethod.Post,
                "/api/v1/appointments",
                patientClient,
                bookKey,
                new BookAppointmentRequest(1, clinic2Slot.DentistId, slots[0].StartUtc, slots[0].EndUtc, null, "INITIAL_REASON"));
            AssertPayloadMismatch(bookDiffDentist);

            var bookDiffClinic = await SendIdempotentAsync(
                HttpMethod.Post,
                "/api/v1/appointments",
                patientClient,
                bookKey,
                new BookAppointmentRequest(2, clinic2Slot.DentistId, clinic2Slot.StartUtc, clinic2Slot.EndUtc, null, "INITIAL_REASON"));
            AssertPayloadMismatch(bookDiffClinic);

            // RescheduleAppointment mismatch variations
            var reschedKey = $"gap5-mm-resched-{Guid.NewGuid():N}";
            var reschedOk = await SendIdempotentAsync(
                HttpMethod.Post,
                $"/api/v1/appointments/{appt1.Id}/reschedule",
                patientClient,
                reschedKey,
                new RescheduleAppointmentRequest(appt1.Version, slots[1].StartUtc, slots[1].EndUtc, "MOVE_ONE"));
            Assert.Equal(HttpStatusCode.OK, reschedOk.StatusCode);

            var reschedDiffSlot = await SendIdempotentAsync(
                HttpMethod.Post,
                $"/api/v1/appointments/{appt1.Id}/reschedule",
                patientClient,
                reschedKey,
                new RescheduleAppointmentRequest(appt1.Version, slots[2].StartUtc, slots[2].EndUtc, "MOVE_ONE"));
            AssertPayloadMismatch(reschedDiffSlot);

            var reschedDiffVersion = await SendIdempotentAsync(
                HttpMethod.Post,
                $"/api/v1/appointments/{appt1.Id}/reschedule",
                patientClient,
                reschedKey,
                new RescheduleAppointmentRequest(appt1.Version + 10, slots[1].StartUtc, slots[1].EndUtc, "MOVE_ONE"));
            AssertPayloadMismatch(reschedDiffVersion);

            // CancelAppointment mismatch variations
            var cancelKey = $"gap5-mm-cancel-{Guid.NewGuid():N}";
            var cancelOk = await SendIdempotentAsync(
                HttpMethod.Post,
                $"/api/v1/appointments/{appt1.Id}/cancel",
                patientClient,
                cancelKey,
                new CancelAppointmentRequest(2, "CANCEL_ONE"));
            Assert.Equal(HttpStatusCode.OK, cancelOk.StatusCode);

            var cancelDiffReason = await SendIdempotentAsync(
                HttpMethod.Post,
                $"/api/v1/appointments/{appt1.Id}/cancel",
                patientClient,
                cancelKey,
                new CancelAppointmentRequest(2, "CANCEL_ALTERED"));
            AssertPayloadMismatch(cancelDiffReason);

            var cancelDiffVersion = await SendIdempotentAsync(
                HttpMethod.Post,
                $"/api/v1/appointments/{appt1.Id}/cancel",
                patientClient,
                cancelKey,
                new CancelAppointmentRequest(99, "CANCEL_ONE"));
            AssertPayloadMismatch(cancelDiffVersion);

            // CheckInAppointment mismatch variations
            var book2 = await SendIdempotentAsync(
                HttpMethod.Post,
                "/api/v1/appointments",
                patientClient,
                $"gap5-mm-book2-{Guid.NewGuid():N}",
                new BookAppointmentRequest(1, dentist1Id, slots[3].StartUtc, slots[3].EndUtc, null, "CHECKIN"));
            Assert.Equal(HttpStatusCode.Created, book2.StatusCode);
            var appt2 = JsonSerializer.Deserialize<AppointmentDto>(book2.Body, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;

            var receptionLogin = await LoginAsync(receptionClient, SyntheticFixtures.ClinicAReceptionistLogin, SyntheticFixtures.DemoPassword);
            receptionClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", receptionLogin.AccessToken);

            var checkInKey = $"gap5-mm-ci-{Guid.NewGuid():N}";
            var checkInOk = await SendIdempotentAsync(
                HttpMethod.Post,
                $"/api/v1/appointments/{appt2.Id}/check-in",
                receptionClient,
                checkInKey,
                new CheckInAppointmentRequest(1));
            Assert.Equal(HttpStatusCode.OK, checkInOk.StatusCode);

            var checkInDiffVersion = await SendIdempotentAsync(
                HttpMethod.Post,
                $"/api/v1/appointments/{appt2.Id}/check-in",
                receptionClient,
                checkInKey,
                new CheckInAppointmentRequest(99));
            AssertPayloadMismatch(checkInDiffVersion);

            // Confirm original cancelled & checked-in appointments remain intact with original values
            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<DentalPracticeDbContext>();
            var persisted1 = await db.Appointments.AsNoTracking().FirstAsync(a => a.Id == appt1.Id);
            Assert.Equal(AppointmentStatus.Cancelled, persisted1.Status);
            Assert.Equal(3, persisted1.Version);
            Assert.Equal(slots[1].StartUtc, persisted1.StartUtc);

            var persisted2 = await db.Appointments.AsNoTracking().FirstAsync(a => a.Id == appt2.Id);
            Assert.Equal(AppointmentStatus.CheckedIn, persisted2.Status);
            Assert.Equal(2, persisted2.Version);
        }
    }

    [Fact]
    public async Task P04_GAP_005_P02_GAP005_ReplayAfterGrantOrStaffRevocation_DeniesWithoutLeakingResponse()
    {
        var (patientClient, _) = await RegisterAndLoginPatientAsync("gap5.revoked");
        using var receptionClient = _factory.CreateClient();
        using (patientClient)
        {
            const string targetDate = "2026-12-23";
            var slotsResp = await patientClient.GetFromJsonAsync<AvailableSlotsResponse>($"/api/v1/clinics/1/available-slots?date={targetDate}");
            Assert.NotNull(slotsResp);
            var dentistId = slotsResp.Slots[0].DentistId;
            var slots = slotsResp.Slots.Where(s => s.DentistId == dentistId).Take(4).ToList();
            Assert.Equal(4, slots.Count);

            // Patient books appointment 1 and reschedules it; then grant is revoked.
            var bookKey = $"gap5-rev-book-{Guid.NewGuid():N}";
            var bookReq = new BookAppointmentRequest(1, dentistId, slots[0].StartUtc, slots[0].EndUtc, null, "REVOKE_TEST");
            var bookOk = await SendIdempotentAsync(HttpMethod.Post, "/api/v1/appointments", patientClient, bookKey, bookReq);
            Assert.Equal(HttpStatusCode.Created, bookOk.StatusCode);
            var appt1 = JsonSerializer.Deserialize<AppointmentDto>(bookOk.Body, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;

            var reschedKey = $"gap5-rev-resched-{Guid.NewGuid():N}";
            var reschedReq = new RescheduleAppointmentRequest(1, slots[1].StartUtc, slots[1].EndUtc, "MOVE_BEFORE_REVOKE");
            var reschedOk = await SendIdempotentAsync(HttpMethod.Post, $"/api/v1/appointments/{appt1.Id}/reschedule", patientClient, reschedKey, reschedReq);
            Assert.Equal(HttpStatusCode.OK, reschedOk.StatusCode);

            Guid patientIdentityId;
            using (var scope = _factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<DentalPracticeDbContext>();
                var apptRow = await db.Appointments.AsNoTracking().FirstAsync(a => a.Id == appt1.Id);
                patientIdentityId = apptRow.PatientIdentityId;

                var grant = await db.ClinicPatientGrants.FirstAsync(g => g.ClinicId == 1 && g.PatientIdentityId == patientIdentityId);
                grant.Status = ClinicPatientGrantStatus.Revoked;
                grant.RevokedAtUtc = DateTimeOffset.UtcNow;
                await db.SaveChangesAsync();
            }

            // Replaying exact or mismatched keys after grant revocation must return 403 and NOT leak appointment details.
            var replayExactBook = await SendIdempotentAsync(HttpMethod.Post, "/api/v1/appointments", patientClient, bookKey, bookReq);
            Assert.Equal(HttpStatusCode.Forbidden, replayExactBook.StatusCode);
            Assert.DoesNotContain(appt1.Id.ToString(), replayExactBook.Body, StringComparison.OrdinalIgnoreCase);

            var replayMismatchBook = await SendIdempotentAsync(
                HttpMethod.Post,
                "/api/v1/appointments",
                patientClient,
                bookKey,
                new BookAppointmentRequest(1, dentistId, slots[2].StartUtc, slots[2].EndUtc, null, "TAMPERED"));
            Assert.Equal(HttpStatusCode.Forbidden, replayMismatchBook.StatusCode);
            Assert.DoesNotContain("idempotency_payload_mismatch", replayMismatchBook.Body, StringComparison.OrdinalIgnoreCase);

            var replayResched = await SendIdempotentAsync(HttpMethod.Post, $"/api/v1/appointments/{appt1.Id}/reschedule", patientClient, reschedKey, reschedReq);
            Assert.Equal(HttpStatusCode.Forbidden, replayResched.StatusCode);
            Assert.DoesNotContain(appt1.Id.ToString(), replayResched.Body, StringComparison.OrdinalIgnoreCase);

            // Create an isolated temporary receptionist for Clinic 1 so seeded users remain untouched.
            var tempStaffLogin = $"temp.rec.{Guid.NewGuid():N}"[..20];
            const string tempStaffPassword = "TempStaff#2026!";
            Guid tempStaffPrincipalId;
            using (var scope = _factory.Services.CreateScope())
            {
                var userManager = scope.ServiceProvider.GetRequiredService<UserManager<Principal>>();
                var db = scope.ServiceProvider.GetRequiredService<DentalPracticeDbContext>();

                var principal = new Principal
                {
                    Id = Guid.NewGuid(),
                    UserName = tempStaffLogin,
                    DisplayName = "Temporary Receptionist",
                    IsActive = true,
                    CreatedAtUtc = DateTimeOffset.UtcNow
                };
                var created = await userManager.CreateAsync(principal, tempStaffPassword);
                Assert.True(created.Succeeded);
                tempStaffPrincipalId = principal.Id;

                db.Memberships.Add(new Membership
                {
                    Id = Guid.NewGuid(),
                    ClinicId = 1,
                    PrincipalId = principal.Id,
                    Capability = ClinicCapability.Receptionist,
                    ValidFromUtc = DateTimeOffset.UtcNow.AddMinutes(-5)
                });

                // Restore patient grant briefly so staff can also book on behalf of patient
                var grant = await db.ClinicPatientGrants.FirstAsync(g => g.ClinicId == 1 && g.PatientIdentityId == patientIdentityId);
                grant.Status = ClinicPatientGrantStatus.Active;
                grant.RevokedAtUtc = null;
                await db.SaveChangesAsync();
            }

            var staffLoginResp = await LoginAsync(receptionClient, tempStaffLogin, tempStaffPassword);
            receptionClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", staffLoginResp.AccessToken);

            var staffBookKey = $"gap5-staff-book-{Guid.NewGuid():N}";
            var staffBookReq = new BookAppointmentRequest(1, dentistId, slots[2].StartUtc, slots[2].EndUtc, patientIdentityId, "STAFF_BOOK");
            var staffBookOk = await SendIdempotentAsync(HttpMethod.Post, "/api/v1/appointments", receptionClient, staffBookKey, staffBookReq);
            Assert.Equal(HttpStatusCode.Created, staffBookOk.StatusCode);
            var staffAppt = JsonSerializer.Deserialize<AppointmentDto>(staffBookOk.Body, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;

            var staffCheckInKey = $"gap5-staff-ci-{Guid.NewGuid():N}";
            var staffCheckInReq = new CheckInAppointmentRequest(staffAppt.Version);
            var staffCheckInOk = await SendIdempotentAsync(HttpMethod.Post, $"/api/v1/appointments/{staffAppt.Id}/check-in", receptionClient, staffCheckInKey, staffCheckInReq);
            Assert.Equal(HttpStatusCode.OK, staffCheckInOk.StatusCode);

            // Revoke the temporary receptionist's Clinic 1 membership in SQL Server.
            using (var scope = _factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<DentalPracticeDbContext>();
                var membership = await db.Memberships.FirstAsync(m => m.PrincipalId == tempStaffPrincipalId && m.ClinicId == 1);
                membership.RevokedAtUtc = DateTimeOffset.UtcNow;
                await db.SaveChangesAsync();
            }

            // Replaying exact or altered keys after staff membership revocation must return 404 without leaking stored response.
            var staffBookReplay = await SendIdempotentAsync(HttpMethod.Post, "/api/v1/appointments", receptionClient, staffBookKey, staffBookReq);
            Assert.Equal(HttpStatusCode.NotFound, staffBookReplay.StatusCode);
            Assert.DoesNotContain(staffAppt.Id.ToString(), staffBookReplay.Body, StringComparison.OrdinalIgnoreCase);

            var staffBookMismatchReplay = await SendIdempotentAsync(
                HttpMethod.Post,
                "/api/v1/appointments",
                receptionClient,
                staffBookKey,
                new BookAppointmentRequest(1, dentistId, slots[3].StartUtc, slots[3].EndUtc, patientIdentityId, "ALTERED"));
            Assert.Equal(HttpStatusCode.NotFound, staffBookMismatchReplay.StatusCode);
            Assert.DoesNotContain("idempotency_payload_mismatch", staffBookMismatchReplay.Body, StringComparison.OrdinalIgnoreCase);

            var staffCheckInReplay = await SendIdempotentAsync(HttpMethod.Post, $"/api/v1/appointments/{staffAppt.Id}/check-in", receptionClient, staffCheckInKey, staffCheckInReq);
            Assert.Equal(HttpStatusCode.NotFound, staffCheckInReplay.StatusCode);
            Assert.DoesNotContain("CheckedIn", staffCheckInReplay.Body, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task P02_GAP005_LegacyNullRequestHashRow_IsRejectedWith409()
    {
        var (patientClient, _) = await RegisterAndLoginPatientAsync("gap5.legacy");
        using (patientClient)
        {
            const string targetDate = "2026-12-24";
            var slotsResp = await patientClient.GetFromJsonAsync<AvailableSlotsResponse>($"/api/v1/clinics/1/available-slots?date={targetDate}");
            Assert.NotNull(slotsResp);
            var slot = slotsResp.Slots[0];

            var legacyKey = $"gap5-legacy-{Guid.NewGuid():N}";
            var bookReq = new BookAppointmentRequest(1, slot.DentistId, slot.StartUtc, slot.EndUtc, null, "LEGACY_ROW");
            var created = await SendIdempotentAsync(HttpMethod.Post, "/api/v1/appointments", patientClient, legacyKey, bookReq);
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            var appt = JsonSerializer.Deserialize<AppointmentDto>(created.Body, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;

            using (var scope = _factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<DentalPracticeDbContext>();
                var record = await db.IdempotencyRecords.FirstAsync(r => r.IdempotencyKey == legacyKey && r.Operation == "BookAppointment");
                record.RequestHash = null;
                await db.SaveChangesAsync();
            }

            var retry = await SendIdempotentAsync(HttpMethod.Post, "/api/v1/appointments", patientClient, legacyKey, bookReq);
            AssertPayloadMismatch(retry);

            using (var scope = _factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<DentalPracticeDbContext>();
                var count = await db.Appointments.AsNoTracking().CountAsync(a => a.Id == appt.Id);
                Assert.Equal(1, count);
            }
        }
    }

    private async Task<(HttpClient Client, LoginResponse Login)> RegisterAndLoginPatientAsync(string prefix)
    {
        var client = _factory.CreateClient();
        var loginName = $"{prefix}.{Guid.NewGuid():N}"[..24];
        const string password = "PatientHardening#2026!";

        var regResp = await client.PostAsJsonAsync("/api/v1/auth/patients/register", new
        {
            login = loginName,
            fullName = $"Patient {prefix}",
            password
        });
        regResp.EnsureSuccessStatusCode();

        var login = await LoginAsync(client, loginName, password);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        return (client, login);
    }

    private static async Task<LoginResponse> LoginAsync(HttpClient client, string login, string password)
    {
        var response = await client.PostAsJsonAsync("/api/v1/auth/login", new { login, password });
        response.EnsureSuccessStatusCode();
        var payload = await response.Content.ReadFromJsonAsync<LoginResponse>();
        Assert.NotNull(payload);
        return payload;
    }

    private static async Task<(HttpStatusCode StatusCode, string Body)> SendIdempotentAsync<TBody>(
        HttpMethod method,
        string path,
        HttpClient client,
        string idempotencyKey,
        TBody body)
    {
        using var message = new HttpRequestMessage(method, path);
        message.Headers.Add("Idempotency-Key", idempotencyKey);
        message.Content = JsonContent.Create(body);
        var response = await client.SendAsync(message);
        var text = await response.Content.ReadAsStringAsync();
        return (response.StatusCode, text);
    }

    private static void AssertPayloadMismatch((HttpStatusCode StatusCode, string Body) response)
    {
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Contains("idempotency_payload_mismatch", response.Body, StringComparison.Ordinal);
    }

    private sealed class InvalidJwtSigningKeyFactory(string connectionString, string signingKey)
        : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseSetting("DentalMode", "synthetic-only");
            builder.UseSetting("ConnectionStrings:Clinic", connectionString);
            builder.UseSetting("Jwt:SigningKey", signingKey);
            builder.ConfigureAppConfiguration((_, configBuilder) =>
            {
                configBuilder.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["DentalMode"] = "synthetic-only",
                    ["ConnectionStrings:Clinic"] = connectionString,
                    ["Jwt:SigningKey"] = signingKey
                });
            });
        }
    }
}
