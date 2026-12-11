using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using DentalPractice.Application;
using DentalPractice.Domain;
using DentalPractice.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace DentalPractice.Tests;

public sealed class Phase2SchedulingAndSecurityTests(DentalPracticeApiFactory factory)
    : IClassFixture<DentalPracticeApiFactory>
{
    private readonly DentalPracticeApiFactory _factory = factory;

    [Fact]
    public async Task P02_F01_PublicDiscoveryAndSlotProjection_AccurateFixturesAndZeroLeakage()
    {
        using var anonClient = _factory.CreateClient();

        // Reject user geolocation coordinates on public clinic discovery.
        var geoRejected = await anonClient.GetAsync("/api/v1/public/clinics?lat=53.80&lng=-1.55");
        Assert.Equal(HttpStatusCode.BadRequest, geoRejected.StatusCode);

        // Town search filters accurately and returns fictional clinic coordinates without internal logins or principal IDs.
        var northbridgeRaw = await anonClient.GetStringAsync("/api/v1/public/clinics?town=Northbridge");
        var northbridge = JsonSerializer.Deserialize<List<PublicClinicProjection>>(northbridgeRaw, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.NotNull(northbridge);
        var clinicA = Assert.Single(northbridge);
        Assert.Equal(1, clinicA.Id);
        Assert.Equal("CLINIC-A", clinicA.Code);
        Assert.Equal("Europe/London", clinicA.Timezone);
        Assert.NotEqual(0, clinicA.Latitude);
        Assert.NotEqual(0, clinicA.Longitude);
        Assert.NotEmpty(clinicA.Dentists);
        AssertNoInternalIdentityLeakage(northbridgeRaw);

        // Public slot projection generates approved 30-minute slots in clinic local timezone with zero patient leakage.
        const string targetDate = "2026-12-14"; // Monday
        var slotsRaw = await anonClient.GetStringAsync($"/api/v1/clinics/1/available-slots?date={targetDate}");
        var slotsResponse = JsonSerializer.Deserialize<AvailableSlotsResponse>(slotsRaw, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.NotNull(slotsResponse);
        Assert.Equal("Europe/London", slotsResponse.LocalTimezone);
        Assert.Equal(targetDate, slotsResponse.Date);
        Assert.NotEmpty(slotsResponse.Slots);
        Assert.All(slotsResponse.Slots, s => Assert.Equal(TimeSpan.FromMinutes(30), s.EndUtc - s.StartUtc));
        AssertNoInternalIdentityLeakage(slotsRaw);

        // Cross-clinic dentist filter returns 404.
        var allClinics = await anonClient.GetFromJsonAsync<List<PublicClinicProjection>>("/api/v1/public/clinics");
        Assert.NotNull(allClinics);
        var clinicB = Assert.Single(allClinics, c => c.Id == 2);
        var clinicBDentistId = clinicB.Dentists[0].DentistId;
        var crossDentistSlots = await anonClient.GetAsync($"/api/v1/clinics/1/available-slots?date={targetDate}&dentistId={clinicBDentistId}");
        Assert.Equal(HttpStatusCode.NotFound, crossDentistSlots.StatusCode);

        // Verify booking removes the slot from available-slots, receptionist sees queue & checks in, and idempotency replays cleanly.
        using var patientClient = _factory.CreateClient();
        var patientLogin = await LoginAsync(patientClient, SyntheticFixtures.PatientClinicALogin, SyntheticFixtures.DemoPassword);
        patientClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", patientLogin.AccessToken);

        var chosenSlot = slotsResponse.Slots.First(s => s.DentistId == clinicA.Dentists[0].DentistId);
        var idemKey = $"f01-book-{Guid.NewGuid():N}";
        var booked = await BookAsync(patientClient, new BookAppointmentRequest(1, chosenSlot.DentistId, chosenSlot.StartUtc, chosenSlot.EndUtc, null, "ROUTINE_EXAM"), idemKey);
        Assert.Equal(HttpStatusCode.Created, booked.StatusCode);
        Assert.NotNull(booked.Appointment);

        // Idempotent replay returns identical appointment ID without creating a second booking.
        var replay = await BookAsync(patientClient, new BookAppointmentRequest(1, chosenSlot.DentistId, chosenSlot.StartUtc, chosenSlot.EndUtc, null, "ROUTINE_EXAM"), idemKey);
        Assert.Equal(HttpStatusCode.Created, replay.StatusCode);
        Assert.Equal(booked.Appointment.Id, replay.Appointment!.Id);

        var slotsAfterBooking = await anonClient.GetFromJsonAsync<AvailableSlotsResponse>($"/api/v1/clinics/1/available-slots?date={targetDate}&dentistId={chosenSlot.DentistId}");
        Assert.NotNull(slotsAfterBooking);
        Assert.DoesNotContain(slotsAfterBooking.Slots, s => s.StartUtc == chosenSlot.StartUtc && s.EndUtc == chosenSlot.EndUtc);

        // Receptionist views queue and checks in the booked appointment.
        using var receptionClient = _factory.CreateClient();
        var receptionLogin = await LoginAsync(receptionClient, SyntheticFixtures.ClinicAReceptionistLogin, SyntheticFixtures.DemoPassword);
        receptionClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", receptionLogin.AccessToken);

        var queue = await receptionClient.GetFromJsonAsync<ReceptionQueueResponse>($"/api/v1/reception/queue?clinicId=1&date={targetDate}");
        Assert.NotNull(queue);
        Assert.Equal("Europe/London", queue.LocalTimezone);
        Assert.Contains(queue.Items, i => i.AppointmentId == booked.Appointment.Id && i.Status == "Booked");

        using var checkInReq = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/appointments/{booked.Appointment.Id}/check-in");
        checkInReq.Headers.Add("Idempotency-Key", $"checkin-{Guid.NewGuid():N}");
        checkInReq.Content = JsonContent.Create(new CheckInAppointmentRequest(booked.Appointment.Version));
        var checkInResp = await receptionClient.SendAsync(checkInReq);
        Assert.Equal(HttpStatusCode.OK, checkInResp.StatusCode);
        var checkedIn = await checkInResp.Content.ReadFromJsonAsync<AppointmentDto>();
        Assert.NotNull(checkedIn);
        Assert.Equal("CheckedIn", checkedIn.Status);
        Assert.Equal(2, checkedIn.Version);
    }

    [Fact]
    public async Task P02_I01_ConcurrentOverlappingBookings_AllowStrictlyOneAndRejectSecondWith409()
    {
        // Register two independent patients for concurrent booking race.
        var (client1, _) = await RegisterAndLoginPatientAsync("race.p1");
        var (client2, _) = await RegisterAndLoginPatientAsync("race.p2");
        using (client1)
        using (client2)
        {
            const string targetDate = "2026-12-15"; // Tuesday
            var slotsResponse = await client1.GetFromJsonAsync<AvailableSlotsResponse>($"/api/v1/clinics/1/available-slots?date={targetDate}");
            Assert.NotNull(slotsResponse);
            var targetSlot = slotsResponse.Slots[2];

            var req1 = new BookAppointmentRequest(1, targetSlot.DentistId, targetSlot.StartUtc, targetSlot.EndUtc, null, "CHECKUP");
            var req2 = new BookAppointmentRequest(1, targetSlot.DentistId, targetSlot.StartUtc, targetSlot.EndUtc, null, "CHECKUP");

            var barrier = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

            var task1 = Task.Run(async () =>
            {
                await barrier.Task;
                return await BookAsync(client1, req1, $"race1-{Guid.NewGuid():N}");
            });

            var task2 = Task.Run(async () =>
            {
                await barrier.Task;
                return await BookAsync(client2, req2, $"race2-{Guid.NewGuid():N}");
            });

            barrier.SetResult();
            var results = await Task.WhenAll(task1, task2);

            Assert.Equal(1, results.Count(r => r.StatusCode == HttpStatusCode.Created));
            Assert.Equal(1, results.Count(r => r.StatusCode == HttpStatusCode.Conflict));

            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<DentalPracticeDbContext>();

            var matchingAppointments = await db.Appointments
                .AsNoTracking()
                .Where(a => a.ClinicId == 1 && a.DentistId == targetSlot.DentistId && a.StartUtc == targetSlot.StartUtc && a.Status != AppointmentStatus.Cancelled)
                .ToListAsync();
            Assert.Single(matchingAppointments);

            var activeClaims = await db.SlotClaims
                .AsNoTracking()
                .Where(c => c.ClinicId == 1 && c.DentistId == targetSlot.DentistId && c.StartUtc == targetSlot.StartUtc && c.IsActive)
                .ToListAsync();
            Assert.Single(activeClaims);
        }
    }

    [Fact]
    public async Task P02_I02_RescheduleIntoOccupiedSlotOrStaleVersion_RollsBackWithOriginalAndZeroOrphanClaims()
    {
        var (clientA, _) = await RegisterAndLoginPatientAsync("resched.a");
        var (clientB, _) = await RegisterAndLoginPatientAsync("resched.b");
        using (clientA)
        using (clientB)
        {
            const string targetDate = "2026-12-16"; // Wednesday
            var slotsResp = await clientA.GetFromJsonAsync<AvailableSlotsResponse>($"/api/v1/clinics/1/available-slots?date={targetDate}");
            Assert.NotNull(slotsResp);
            var dentistId = slotsResp.Slots[0].DentistId;
            var dentistSlots = slotsResp.Slots.Where(s => s.DentistId == dentistId).Take(3).ToList();
            Assert.Equal(3, dentistSlots.Count);

            var slot1 = dentistSlots[0];
            var slot2 = dentistSlots[1];
            var slot3 = dentistSlots[2];

            var bookedA = await BookAsync(clientA, new BookAppointmentRequest(1, dentistId, slot1.StartUtc, slot1.EndUtc), $"ra-{Guid.NewGuid():N}");
            var bookedB = await BookAsync(clientB, new BookAppointmentRequest(1, dentistId, slot2.StartUtc, slot2.EndUtc), $"rb-{Guid.NewGuid():N}");
            Assert.Equal(HttpStatusCode.Created, bookedA.StatusCode);
            Assert.Equal(HttpStatusCode.Created, bookedB.StatusCode);
            var apptA = bookedA.Appointment!;

            // Attempt reschedule of A into B's occupied slot -> 409 Conflict.
            using var occupiedReq = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/appointments/{apptA.Id}/reschedule");
            occupiedReq.Headers.Add("Idempotency-Key", $"resched-occ-{Guid.NewGuid():N}");
            occupiedReq.Content = JsonContent.Create(new RescheduleAppointmentRequest(apptA.Version, slot2.StartUtc, slot2.EndUtc, "PATIENT_REQUEST"));
            var occupiedResp = await clientA.SendAsync(occupiedReq);
            Assert.Equal(HttpStatusCode.Conflict, occupiedResp.StatusCode);

            // Attempt reschedule with stale version -> 409 Conflict.
            using var staleReq = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/appointments/{apptA.Id}/reschedule");
            staleReq.Headers.Add("Idempotency-Key", $"resched-stale-{Guid.NewGuid():N}");
            staleReq.Content = JsonContent.Create(new RescheduleAppointmentRequest(apptA.Version + 99, slot3.StartUtc, slot3.EndUtc, "PATIENT_REQUEST"));
            var staleResp = await clientA.SendAsync(staleReq);
            Assert.Equal(HttpStatusCode.Conflict, staleResp.StatusCode);

            // Verify DB state: original booking A intact at slot1, version 1, original claim active, zero orphan SlotClaims.
            using (var scope = _factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<DentalPracticeDbContext>();
                var apptAAfterFail = await db.Appointments.AsNoTracking().FirstAsync(a => a.Id == apptA.Id);
                Assert.Equal(AppointmentStatus.Booked, apptAAfterFail.Status);
                Assert.Equal(1, apptAAfterFail.Version);
                Assert.Equal(slot1.StartUtc, apptAAfterFail.StartUtc);

                var claimsForA = await db.SlotClaims.AsNoTracking().Where(c => c.AppointmentId == apptA.Id).ToListAsync();
                var singleClaim = Assert.Single(claimsForA);
                Assert.True(singleClaim.IsActive);
                Assert.Equal(slot1.StartUtc, singleClaim.StartUtc);

                var activeClaimsAtSlot3 = await db.SlotClaims.AsNoTracking().CountAsync(c => c.DentistId == dentistId && c.StartUtc == slot3.StartUtc && c.IsActive);
                Assert.Equal(0, activeClaimsAtSlot3);
            }

            // Valid reschedule of A into unoccupied slot3 -> 200 OK, original claim deactivated, new claim active.
            using var validReq = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/appointments/{apptA.Id}/reschedule");
            validReq.Headers.Add("Idempotency-Key", $"resched-ok-{Guid.NewGuid():N}");
            validReq.Content = JsonContent.Create(new RescheduleAppointmentRequest(apptA.Version, slot3.StartUtc, slot3.EndUtc, "PATIENT_REQUEST"));
            var validResp = await clientA.SendAsync(validReq);
            Assert.Equal(HttpStatusCode.OK, validResp.StatusCode);
            var rescheduled = await validResp.Content.ReadFromJsonAsync<AppointmentDto>();
            Assert.NotNull(rescheduled);
            Assert.Equal(2, rescheduled.Version);
            Assert.Equal(slot3.StartUtc, rescheduled.StartUtc);
            Assert.Equal(slot1.StartUtc, rescheduled.RescheduledFromStartUtc);
            Assert.Equal(1, rescheduled.RescheduledFromVersion);
        }
    }

    [Fact]
    public async Task P02_S01_CrossPatientAndCrossClinicAccess_DeniedWith404Or403AndZeroChanges()
    {
        var (patientAClient, _) = await RegisterAndLoginPatientAsync("sec.pa");
        var (patientBClient, _) = await RegisterAndLoginPatientAsync("sec.pb");
        using (patientAClient)
        using (patientBClient)
        {
            const string targetDate = "2026-12-17"; // Thursday
            var slotsResp = await patientAClient.GetFromJsonAsync<AvailableSlotsResponse>($"/api/v1/clinics/1/available-slots?date={targetDate}");
            Assert.NotNull(slotsResp);
            var slot1 = slotsResp.Slots[0];
            var slot2 = slotsResp.Slots[1];

            var bookedA = await BookAsync(patientAClient, new BookAppointmentRequest(1, slot1.DentistId, slot1.StartUtc, slot1.EndUtc), $"sec-book-{Guid.NewGuid():N}");
            Assert.Equal(HttpStatusCode.Created, bookedA.StatusCode);
            var apptA = bookedA.Appointment!;

            // Patient B cannot view, reschedule, cancel, check-in, or read Clinic 1 queue.
            Assert.Equal(HttpStatusCode.NotFound, (await patientBClient.GetAsync($"/api/v1/appointments/{apptA.Id}")).StatusCode);

            using (var reschedMsg = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/appointments/{apptA.Id}/reschedule"))
            {
                reschedMsg.Headers.Add("Idempotency-Key", $"s01-r-{Guid.NewGuid():N}");
                reschedMsg.Content = JsonContent.Create(new RescheduleAppointmentRequest(1, slot2.StartUtc, slot2.EndUtc, "UNAUTHORIZED"));
                Assert.Equal(HttpStatusCode.NotFound, (await patientBClient.SendAsync(reschedMsg)).StatusCode);
            }

            using (var cancelMsg = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/appointments/{apptA.Id}/cancel"))
            {
                cancelMsg.Headers.Add("Idempotency-Key", $"s01-c-{Guid.NewGuid():N}");
                cancelMsg.Content = JsonContent.Create(new CancelAppointmentRequest(1, "UNAUTHORIZED"));
                Assert.Equal(HttpStatusCode.NotFound, (await patientBClient.SendAsync(cancelMsg)).StatusCode);
            }

            using (var checkInMsg = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/appointments/{apptA.Id}/check-in"))
            {
                checkInMsg.Headers.Add("Idempotency-Key", $"s01-ci-{Guid.NewGuid():N}");
                checkInMsg.Content = JsonContent.Create(new CheckInAppointmentRequest(1));
                Assert.Equal(HttpStatusCode.NotFound, (await patientBClient.SendAsync(checkInMsg)).StatusCode);
            }

            Assert.Equal(HttpStatusCode.Forbidden, (await patientBClient.GetAsync($"/api/v1/reception/queue?clinicId=1&date={targetDate}")).StatusCode);

            // Dual-clinician (Receptionist in Clinic 2, Dentist in Clinic 1) cannot read Clinic 1 queue or check-in/cancel/view Clinic 1 patient appointment.
            using var clinicBReceptionClient = _factory.CreateClient();
            var dualLogin = await LoginAsync(clinicBReceptionClient, SyntheticFixtures.DualClinicianLogin, SyntheticFixtures.DemoPassword);
            clinicBReceptionClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", dualLogin.AccessToken);

            var crossQueue = await clinicBReceptionClient.GetAsync($"/api/v1/reception/queue?clinicId=1&date={targetDate}");
            Assert.Equal(HttpStatusCode.Forbidden, crossQueue.StatusCode);
            Assert.DoesNotContain("Synthetic clinic A", await crossQueue.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);

            Assert.Equal(HttpStatusCode.NotFound, (await clinicBReceptionClient.GetAsync($"/api/v1/appointments/{apptA.Id}")).StatusCode);

            using (var crossCheckIn = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/appointments/{apptA.Id}/check-in"))
            {
                crossCheckIn.Headers.Add("Idempotency-Key", $"s01-xci-{Guid.NewGuid():N}");
                crossCheckIn.Content = JsonContent.Create(new CheckInAppointmentRequest(1));
                Assert.Equal(HttpStatusCode.NotFound, (await clinicBReceptionClient.SendAsync(crossCheckIn)).StatusCode);
            }

            // ClinicAdmin cannot access reception queue or check-in.
            using var adminClient = _factory.CreateClient();
            var adminLogin = await LoginAsync(adminClient, SyntheticFixtures.ClinicAAdminLogin, SyntheticFixtures.DemoPassword);
            adminClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminLogin.AccessToken);
            Assert.Equal(HttpStatusCode.Forbidden, (await adminClient.GetAsync($"/api/v1/reception/queue?clinicId=1&date={targetDate}")).StatusCode);

            // Verify Patient A's appointment remains intact in SQL Server, and Patient A can still cancel it legitimately.
            using (var scope = _factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<DentalPracticeDbContext>();
                var intact = await db.Appointments.AsNoTracking().FirstAsync(a => a.Id == apptA.Id);
                Assert.Equal(AppointmentStatus.Booked, intact.Status);
                Assert.Equal(1, intact.Version);
            }

            using var ownerCancel = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/appointments/{apptA.Id}/cancel");
            ownerCancel.Headers.Add("Idempotency-Key", $"owner-cancel-{Guid.NewGuid():N}");
            ownerCancel.Content = JsonContent.Create(new CancelAppointmentRequest(1, "NO_LONGER_NEEDED"));
            var cancelResp = await patientAClient.SendAsync(ownerCancel);
            Assert.Equal(HttpStatusCode.OK, cancelResp.StatusCode);
            var cancelled = await cancelResp.Content.ReadFromJsonAsync<AppointmentDto>();
            Assert.NotNull(cancelled);
            Assert.Equal("Cancelled", cancelled.Status);
            Assert.Equal(2, cancelled.Version);
        }
    }

    private async Task<(HttpClient Client, LoginResponse Login)> RegisterAndLoginPatientAsync(string prefix)
    {
        var client = _factory.CreateClient();
        var loginName = $"{prefix}.{Guid.NewGuid():N}"[..24];
        const string password = "PatientBooking#2026!";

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

    private static async Task<(HttpStatusCode StatusCode, AppointmentDto? Appointment)> BookAsync(
        HttpClient client,
        BookAppointmentRequest request,
        string idempotencyKey)
    {
        using var message = new HttpRequestMessage(HttpMethod.Post, "/api/v1/appointments");
        message.Headers.Add("Idempotency-Key", idempotencyKey);
        message.Content = JsonContent.Create(request);
        var response = await client.SendAsync(message);
        AppointmentDto? dto = null;
        if (response.IsSuccessStatusCode)
        {
            dto = await response.Content.ReadFromJsonAsync<AppointmentDto>();
        }
        return (response.StatusCode, dto);
    }

    private static void AssertNoInternalIdentityLeakage(string jsonBody)
    {
        Assert.DoesNotContain("principalId", jsonBody, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("dentist.clinica", jsonBody, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("dual.clinician", jsonBody, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("patient.clinica", jsonBody, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Samira Vance", jsonBody, StringComparison.OrdinalIgnoreCase);
    }
}
