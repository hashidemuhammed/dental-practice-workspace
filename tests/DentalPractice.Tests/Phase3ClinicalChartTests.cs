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

public sealed class Phase3ClinicalChartTests(DentalPracticeApiFactory factory)
    : IClassFixture<DentalPracticeApiFactory>
{
    private readonly DentalPracticeApiFactory _factory = factory;
    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task P03_F01_TwoHistories_VerifyOne_AmendLater_PreservesFullTraceability()
    {
        var (patientClient, patientId) = await RegisterPatientWithClinic1GrantAsync("p03.f01");
        using var receptionClient = await LoginStaffClientAsync(SyntheticFixtures.ClinicAReceptionistLogin);
        using var adminClient = await LoginStaffClientAsync(SyntheticFixtures.ClinicAAdminLogin);
        using var dentistClient = await LoginStaffClientAsync(SyntheticFixtures.ClinicADentistLogin);
        using (patientClient)
        {
            var reg = await RegisterClinicPatientAsync(receptionClient, 1, $"CHART-F01-{Guid.NewGuid():N}"[..18], "F01 Patient", patientId);
            await CreateCareGrantAsync(adminClient, 1, reg.Id, await GetDentistProfileIdAsync(1, SyntheticFixtures.ClinicADentistLogin));

            // 1. Patient submits two unverified history reports.
            var report1Resp = await patientClient.PostAsJsonAsync(
                "/api/v1/patient/history-reports?purpose=patient_self_report",
                new SubmitPatientHistoryReportRequest(reg.Id, "history", "MedicalHistory", "Fictional mild asthma since childhood", null, null, null));
            Assert.Equal(HttpStatusCode.Created, report1Resp.StatusCode);
            var report1 = await report1Resp.Content.ReadFromJsonAsync<PatientHistoryReportResultDto>(WebJson);
            Assert.NotNull(report1);
            Assert.Equal("PatientReported", report1.Source);
            Assert.Equal("Unverified", report1.VerificationState);

            var report2Resp = await patientClient.PostAsJsonAsync(
                "/api/v1/patient/history-reports?purpose=patient_self_report",
                new SubmitPatientHistoryReportRequest(reg.Id, "history", "MedicationHistory", "Fictional inhaler PRN", null, null, null));
            Assert.Equal(HttpStatusCode.Created, report2Resp.StatusCode);
            var report2 = await report2Resp.Content.ReadFromJsonAsync<PatientHistoryReportResultDto>(WebJson);
            Assert.NotNull(report2);

            // 2. Dentist verifies the first entry.
            var verifyResp = await dentistClient.PostAsJsonAsync(
                $"/api/v1/chart/{reg.Id}/verify?purpose=direct_care",
                new ChartVerifyRequest(report2.RegistrationVersion, "Verify", TargetEntryId: report1.HistoryEntryId, VerificationNote: "Confirmed with patient"));
            Assert.Equal(HttpStatusCode.OK, verifyResp.StatusCode);
            var chartAfterVerify = await verifyResp.Content.ReadFromJsonAsync<PatientChartDto>(WebJson);
            Assert.NotNull(chartAfterVerify);
            Assert.Equal(report2.RegistrationVersion + 1, chartAfterVerify.Version);

            // 3. Dentist amends the verified entry later -> creates NEW linked revision preserving original verbatim.
            var amendResp = await dentistClient.PostAsJsonAsync(
                $"/api/v1/chart/{reg.Id}/verify?purpose=direct_care",
                new ChartVerifyRequest(
                    chartAfterVerify.Version,
                    "Amend",
                    TargetEntryId: report1.HistoryEntryId,
                    AmendedStatement: "Fictional childhood asthma resolved in adulthood",
                    VerificationNote: "Clarified timeline"));
            Assert.Equal(HttpStatusCode.OK, amendResp.StatusCode);
            var chartAfterAmend = await amendResp.Content.ReadFromJsonAsync<PatientChartDto>(WebJson);
            Assert.NotNull(chartAfterAmend);

            // Active chart shows amended revision + second unverified entry (not the superseded original).
            Assert.Equal(2, chartAfterAmend.HistoryEntries.Count);
            var amendedActive = Assert.Single(chartAfterAmend.HistoryEntries, e => e.SupersedesEntryId == report1.HistoryEntryId);
            Assert.Equal("ClinicianRecorded", amendedActive.Source);
            Assert.Equal("Verified", amendedActive.VerificationState);
            Assert.Equal("Fictional childhood asthma resolved in adulthood", amendedActive.Statement);

            // 4. Subsequent patient update creates a separate unverified entry and does NOT overwrite clinician-verified allergy status.
            var dentistNkaResp = await dentistClient.PostAsJsonAsync(
                $"/api/v1/chart/{reg.Id}/verify?purpose=direct_care",
                new ChartVerifyRequest(chartAfterAmend.Version, "RecordAllergyStatus", AllergyAssertionType: "NoKnownAllergies", VerificationNote: "Verified NKA"));
            Assert.Equal(HttpStatusCode.OK, dentistNkaResp.StatusCode);

            var laterPatientReport = await patientClient.PostAsJsonAsync(
                "/api/v1/patient/history-reports?purpose=patient_self_report",
                new SubmitPatientHistoryReportRequest(reg.Id, "allergy", null, "Later patient allergy note", "Latex", "Mild rash", "Mild"));
            Assert.Equal(HttpStatusCode.Created, laterPatientReport.StatusCode);

            var chartAfterLaterPatient = await dentistClient.GetFromJsonAsync<PatientChartDto>(
                $"/api/v1/clinic-patients/{reg.Id}/chart?purpose=direct_care",
                WebJson);
            Assert.NotNull(chartAfterLaterPatient);
            Assert.Equal("NoKnownAllergies", chartAfterLaterPatient.AllergyContext.Status);
            Assert.Equal("Verified", chartAfterLaterPatient.AllergyContext.VerificationState);

            // 5. Full history trace preserves original statement, verification event, amendment, and subsequent unverified report.
            var fullHistory = await dentistClient.GetFromJsonAsync<PatientChartHistoryDto>(
                $"/api/v1/chart/{reg.Id}/history?purpose=direct_care",
                WebJson);
            Assert.NotNull(fullHistory);
            Assert.Contains(fullHistory.HistoryEntries, h => h.Id == report1.HistoryEntryId && h.Statement == "Fictional mild asthma since childhood" && h.VerificationState == "Verified");
            Assert.Contains(fullHistory.HistoryEntries, h => h.SupersedesEntryId == report1.HistoryEntryId && h.Statement == "Fictional childhood asthma resolved in adulthood");
            Assert.Contains(fullHistory.HistoryEntries, h => h.Statement == "Later patient allergy note" && h.Source == "PatientReported" && h.VerificationState == "Unverified");
            Assert.Contains(fullHistory.VerificationEvents, v => v.Action == "Verify" && v.HistoryEntryId == report1.HistoryEntryId);
            Assert.Contains(fullHistory.VerificationEvents, v => v.Action == "Amended" && v.SupersedesEntryId == report1.HistoryEntryId);
        }
    }

    [Fact]
    public async Task P03_S01_ChartAndHistoryAccess_DeniedForUnauthorizedRolesAndPurposesWithZeroLeakage()
    {
        var (patientClient, patientId) = await RegisterPatientWithClinic1GrantAsync("p03.s01");
        var (otherPatientClient, _) = await RegisterPatientWithClinic1GrantAsync("p03.s01.other");
        using var receptionClient = await LoginStaffClientAsync(SyntheticFixtures.ClinicAReceptionistLogin);
        using var adminClient = await LoginStaffClientAsync(SyntheticFixtures.ClinicAAdminLogin);
        using var reviewerClient = await LoginStaffClientAsync(SyntheticFixtures.PlatformReviewerLogin);
        using var unrelatedSameClinicDentist = await LoginStaffClientAsync(SyntheticFixtures.DualClinicianLogin); // Dentist in Clinic 1, NO care grant
        using var clinicBDentist = await LoginStaffClientAsync(SyntheticFixtures.ClinicBDentistLogin);
        using var clinicADentist = await LoginStaffClientAsync(SyntheticFixtures.ClinicADentistLogin);
        using (patientClient)
        using (otherPatientClient)
        {
            var reg = await RegisterClinicPatientAsync(receptionClient, 1, $"CHART-S01-{Guid.NewGuid():N}"[..18], "S01 Patient", patientId);
            var dentistAProfileId = await GetDentistProfileIdAsync(1, SyntheticFixtures.ClinicADentistLogin);
            await CreateCareGrantAsync(adminClient, 1, reg.Id, dentistAProfileId);

            // Patient submits sensitive allergy & history; even with ClinicPatientGrant + Appointment booking, unrelated roles get zero chart access.
            var reportResp = await patientClient.PostAsJsonAsync(
                "/api/v1/patient/history-reports?purpose=patient_self_report",
                new SubmitPatientHistoryReportRequest(reg.Id, "allergy", null, "SecretPenicillinNote", "Penicillin", "Anaphylaxis", "Severe"));
            Assert.Equal(HttpStatusCode.Created, reportResp.StatusCode);

            // Demographics endpoint for Receptionist returns ONLY operational identity fields (zero clinical/allergy/history keys).
            var demoResp = await receptionClient.GetAsync($"/api/v1/clinic-patients/{reg.Id}/demographics?purpose=operational_lookup");
            Assert.Equal(HttpStatusCode.OK, demoResp.StatusCode);
            var demoJson = await demoResp.Content.ReadAsStringAsync();
            Assert.DoesNotContain("allergy", demoJson, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("history", demoJson, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("verification", demoJson, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Penicillin", demoJson, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("SecretPenicillinNote", demoJson, StringComparison.OrdinalIgnoreCase);

            // ClinicAdmin, PlatformReviewer, and unrelated dentists are denied demographics.
            AssertDenied(await adminClient.GetAsync($"/api/v1/clinic-patients/{reg.Id}/demographics?purpose=direct_care"));
            AssertDenied(await reviewerClient.GetAsync($"/api/v1/clinic-patients/{reg.Id}/demographics?purpose=direct_care"));
            AssertDenied(await unrelatedSameClinicDentist.GetAsync($"/api/v1/clinic-patients/{reg.Id}/demographics?purpose=direct_care"));

            // Chart and History endpoints deny Receptionist, ClinicAdmin, PlatformReviewer, Patient, OtherPatient, Unrelated Same-Clinic Dentist, and Clinic B Dentist.
            HttpClient[] forbiddenCallers =
            [
                receptionClient,
                adminClient,
                reviewerClient,
                patientClient,
                otherPatientClient,
                unrelatedSameClinicDentist,
                clinicBDentist
            ];

            foreach (var caller in forbiddenCallers)
            {
                var chartResp = await caller.GetAsync($"/api/v1/clinic-patients/{reg.Id}/chart?purpose=direct_care");
                var chartBody = await chartResp.Content.ReadAsStringAsync();
                Assert.True(chartResp.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.NotFound, $"Unexpected {chartResp.StatusCode}");
                Assert.DoesNotContain("Penicillin", chartBody, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("SecretPenicillinNote", chartBody, StringComparison.OrdinalIgnoreCase);

                var histResp = await caller.GetAsync($"/api/v1/chart/{reg.Id}/history?purpose=direct_care");
                var histBody = await histResp.Content.ReadAsStringAsync();
                Assert.True(histResp.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.NotFound, $"Unexpected {histResp.StatusCode}");
                Assert.DoesNotContain("Penicillin", histBody, StringComparison.OrdinalIgnoreCase);

                var verifyResp = await caller.PostAsJsonAsync(
                    $"/api/v1/chart/{reg.Id}/verify?purpose=direct_care",
                    new ChartVerifyRequest(2, "RecordAllergyStatus", AllergyAssertionType: "NoKnownAllergies"));
                Assert.True(verifyResp.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.NotFound, $"Unexpected {verifyResp.StatusCode}");
            }

            // Care-granted dentist with WRONG or MISSING purpose is rejected with 403 invalid_purpose.
            var missingPurpose = await clinicADentist.GetAsync($"/api/v1/clinic-patients/{reg.Id}/chart");
            Assert.Equal(HttpStatusCode.Forbidden, missingPurpose.StatusCode);
            Assert.Contains("invalid_purpose", await missingPurpose.Content.ReadAsStringAsync(), StringComparison.Ordinal);

            var wrongPurpose = await clinicADentist.GetAsync($"/api/v1/chart/{reg.Id}/history?purpose=operational_lookup");
            Assert.Equal(HttpStatusCode.Forbidden, wrongPurpose.StatusCode);
            Assert.Contains("invalid_purpose", await wrongPurpose.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task P03_F02_UnknownVsExplicitNoKnownAllergiesVsPresent_DistinctStatesWithoutInference()
    {
        var (patientClient, patientId) = await RegisterPatientWithClinic1GrantAsync("p03.f02");
        using var receptionClient = await LoginStaffClientAsync(SyntheticFixtures.ClinicAReceptionistLogin);
        using var adminClient = await LoginStaffClientAsync(SyntheticFixtures.ClinicAAdminLogin);
        using var dentistClient = await LoginStaffClientAsync(SyntheticFixtures.ClinicADentistLogin);
        using (patientClient)
        {
            var reg = await RegisterClinicPatientAsync(receptionClient, 1, $"CHART-F02-{Guid.NewGuid():N}"[..18], "F02 Patient", patientId);
            await CreateCareGrantAsync(adminClient, 1, reg.Id, await GetDentistProfileIdAsync(1, SyntheticFixtures.ClinicADentistLogin));

            // 1. Fresh registration -> Unknown / None / NotAssessed (never inferred as NoKnownAllergies).
            var initialChart = await dentistClient.GetFromJsonAsync<PatientChartDto>($"/api/v1/clinic-patients/{reg.Id}/chart?purpose=direct_care", WebJson);
            Assert.NotNull(initialChart);
            Assert.Equal("Unknown", initialChart.AllergyContext.Status);
            Assert.Equal("None", initialChart.AllergyContext.Source);
            Assert.Equal("NotAssessed", initialChart.AllergyContext.VerificationState);

            // 2. Patient submits explicit NoKnownAllergies -> NoKnownAllergies / PatientReported / Unverified.
            var nkaResp = await patientClient.PostAsJsonAsync(
                "/api/v1/patient/history-reports?purpose=patient_self_report",
                new SubmitPatientHistoryReportRequest(reg.Id, "no_known_allergies", null, "No known allergies reported by patient"));
            Assert.Equal(HttpStatusCode.Created, nkaResp.StatusCode);
            var nkaResult = await nkaResp.Content.ReadFromJsonAsync<PatientHistoryReportResultDto>(WebJson);
            Assert.NotNull(nkaResult);

            var unverifiedNkaChart = await dentistClient.GetFromJsonAsync<PatientChartDto>($"/api/v1/clinic-patients/{reg.Id}/chart?purpose=direct_care", WebJson);
            Assert.NotNull(unverifiedNkaChart);
            Assert.Equal("NoKnownAllergies", unverifiedNkaChart.AllergyContext.Status);
            Assert.Equal("PatientReported", unverifiedNkaChart.AllergyContext.Source);
            Assert.Equal("Unverified", unverifiedNkaChart.AllergyContext.VerificationState);

            // 3. Dentist verifies NKA -> Verified.
            var verifyNkaResp = await dentistClient.PostAsJsonAsync(
                $"/api/v1/chart/{reg.Id}/verify?purpose=direct_care",
                new ChartVerifyRequest(unverifiedNkaChart.Version, "Verify", TargetEntryId: nkaResult.HistoryEntryId, VerificationNote: "Confirmed NKA"));
            Assert.Equal(HttpStatusCode.OK, verifyNkaResp.StatusCode);
            var verifiedNkaChart = await verifyNkaResp.Content.ReadFromJsonAsync<PatientChartDto>(WebJson);
            Assert.NotNull(verifiedNkaChart);
            Assert.Equal("NoKnownAllergies", verifiedNkaChart.AllergyContext.Status);
            Assert.Equal("Verified", verifiedNkaChart.AllergyContext.VerificationState);

            // 4. Dentist records explicit Allergy -> Present / ClinicianRecorded / Verified.
            var presentResp = await dentistClient.PostAsJsonAsync(
                $"/api/v1/chart/{reg.Id}/verify?purpose=direct_care",
                new ChartVerifyRequest(verifiedNkaChart.Version, "RecordAllergyStatus", AllergyAssertionType: "Allergy", Allergen: "Amoxicillin", ReactionSummary: "Rash", ReportedSeverityLabel: "Moderate", VerificationNote: "Verified allergy"));
            Assert.Equal(HttpStatusCode.OK, presentResp.StatusCode);
            var presentChart = await presentResp.Content.ReadFromJsonAsync<PatientChartDto>(WebJson);
            Assert.NotNull(presentChart);
            Assert.Equal("Present", presentChart.AllergyContext.Status);
            Assert.Equal("ClinicianRecorded", presentChart.AllergyContext.Source);
            Assert.Equal("Verified", presentChart.AllergyContext.VerificationState);
        }
    }

    [Fact]
    public async Task P03_I01_RevokedCareGrantOrStaleVersionOrConcurrentVerify_BlocksMutationAndWritesRedactedAudit()
    {
        var (patientClient, patientId) = await RegisterPatientWithClinic1GrantAsync("p03.i01");
        using var receptionClient = await LoginStaffClientAsync(SyntheticFixtures.ClinicAReceptionistLogin);
        using var adminClient = await LoginStaffClientAsync(SyntheticFixtures.ClinicAAdminLogin);
        using var dentistClient1 = await LoginStaffClientAsync(SyntheticFixtures.ClinicADentistLogin);
        using var dentistClient2 = await LoginStaffClientAsync(SyntheticFixtures.ClinicADentistLogin);
        using (patientClient)
        {
            var reg = await RegisterClinicPatientAsync(receptionClient, 1, $"CHART-I01-{Guid.NewGuid():N}"[..18], "I01 Patient", patientId);
            var grant = await CreateCareGrantAsync(adminClient, 1, reg.Id, await GetDentistProfileIdAsync(1, SyntheticFixtures.ClinicADentistLogin));

            var repResp = await patientClient.PostAsJsonAsync(
                "/api/v1/patient/history-reports?purpose=patient_self_report",
                new SubmitPatientHistoryReportRequest(reg.Id, "history", "MedicalHistory", "Concurrent verify test history"));
            Assert.Equal(HttpStatusCode.Created, repResp.StatusCode);
            var rep = await repResp.Content.ReadFromJsonAsync<PatientHistoryReportResultDto>(WebJson);
            Assert.NotNull(rep);

            // 1. Stale ExpectedVersion returns 409 version_conflict.
            var staleResp = await dentistClient1.PostAsJsonAsync(
                $"/api/v1/chart/{reg.Id}/verify?purpose=direct_care",
                new ChartVerifyRequest(rep.RegistrationVersion + 10, "Verify", TargetEntryId: rep.HistoryEntryId));
            Assert.Equal(HttpStatusCode.Conflict, staleResp.StatusCode);
            Assert.Contains("version_conflict", await staleResp.Content.ReadAsStringAsync(), StringComparison.Ordinal);

            // 2. Concurrent verifies at same expectedVersion -> strictly 1 succeeds (200) and 1 gets 409 version_conflict.
            var reqPayload = new ChartVerifyRequest(rep.RegistrationVersion, "Verify", TargetEntryId: rep.HistoryEntryId, VerificationNote: "Parallel verify");
            var task1 = dentistClient1.PostAsJsonAsync($"/api/v1/chart/{reg.Id}/verify?purpose=direct_care", reqPayload);
            var task2 = dentistClient2.PostAsJsonAsync($"/api/v1/chart/{reg.Id}/verify?purpose=direct_care", reqPayload);
            var results = await Task.WhenAll(task1, task2);
            Assert.Single(results, r => r.StatusCode == HttpStatusCode.OK);
            Assert.Single(results, r => r.StatusCode == HttpStatusCode.Conflict);

            // 3. Revoke care grant -> immediate 403 block on subsequent chart read & verify.
            var revokeResp = await adminClient.PostAsync($"/api/v1/clinics/1/care-grants/{grant.GrantId}/revoke", null);
            Assert.Equal(HttpStatusCode.OK, revokeResp.StatusCode);

            var readAfterRevoke = await dentistClient1.GetAsync($"/api/v1/clinic-patients/{reg.Id}/chart?purpose=direct_care");
            Assert.Equal(HttpStatusCode.Forbidden, readAfterRevoke.StatusCode);

            var verifyAfterRevoke = await dentistClient1.PostAsJsonAsync(
                $"/api/v1/chart/{reg.Id}/verify?purpose=direct_care",
                new ChartVerifyRequest(rep.RegistrationVersion + 1, "RecordAllergyStatus", AllergyAssertionType: "NoKnownAllergies"));
            Assert.Equal(HttpStatusCode.Forbidden, verifyAfterRevoke.StatusCode);
        }
    }

    [Fact]
    public async Task P03_AuditRedaction_NoClinicalTextOrAllergenNamesLogged()
    {
        var (patientClient, patientId) = await RegisterPatientWithClinic1GrantAsync("p03.audit");
        using var receptionClient = await LoginStaffClientAsync(SyntheticFixtures.ClinicAReceptionistLogin);
        using var adminClient = await LoginStaffClientAsync(SyntheticFixtures.ClinicAAdminLogin);
        using var dentistClient = await LoginStaffClientAsync(SyntheticFixtures.ClinicADentistLogin);
        using (patientClient)
        {
            const string uniqueStatement = "UniqueClinicalStatementXYZ987";
            const string uniqueAllergen = "UniquePenicillinAllergenXYZ987";

            var reg = await RegisterClinicPatientAsync(receptionClient, 1, $"CHART-AUD-{Guid.NewGuid():N}"[..18], "Audit Patient", patientId);
            await CreateCareGrantAsync(adminClient, 1, reg.Id, await GetDentistProfileIdAsync(1, SyntheticFixtures.ClinicADentistLogin));

            var repResp = await patientClient.PostAsJsonAsync(
                "/api/v1/patient/history-reports?purpose=patient_self_report",
                new SubmitPatientHistoryReportRequest(reg.Id, "allergy", null, uniqueStatement, uniqueAllergen, "Hives", "Moderate"));
            Assert.Equal(HttpStatusCode.Created, repResp.StatusCode);
            var rep = await repResp.Content.ReadFromJsonAsync<PatientHistoryReportResultDto>(WebJson);
            Assert.NotNull(rep);

            var verifyResp = await dentistClient.PostAsJsonAsync(
                $"/api/v1/chart/{reg.Id}/verify?purpose=direct_care",
                new ChartVerifyRequest(rep.RegistrationVersion, "Verify", TargetEntryId: rep.HistoryEntryId, VerificationNote: "UniqueVerificationNoteXYZ987"));
            Assert.Equal(HttpStatusCode.OK, verifyResp.StatusCode);

            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<DentalPracticeDbContext>();
            var recentAudits = await db.AuditEvents.AsNoTracking().ToListAsync();
            Assert.NotEmpty(recentAudits);
            foreach (var evt in recentAudits)
            {
                var combined = $"{evt.Action} {evt.ResourceType} {evt.ResourceId} {evt.Outcome} {evt.Reason}";
                Assert.DoesNotContain(uniqueStatement, combined, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain(uniqueAllergen, combined, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("UniqueVerificationNoteXYZ987", combined, StringComparison.OrdinalIgnoreCase);
            }
        }
    }

    [Fact]
    public async Task P03_U01_CareScopedDentistPreEncounterRead_ReturnsAllergyContextSourceAndVerificationState()
    {
        using var dentistClient = await LoginStaffClientAsync(SyntheticFixtures.ClinicADentistLogin);
        var scopedPatients = await dentistClient.GetFromJsonAsync<List<PatientDemographicsDto>>("/api/v1/clinic-patients?clinicId=1", WebJson);
        Assert.NotNull(scopedPatients);
        var seededPatient = Assert.Single(scopedPatients, p => p.ChartRef == "CHART-A-0001");

        var chart = await dentistClient.GetFromJsonAsync<PatientChartDto>($"/api/v1/clinic-patients/{seededPatient.Id}/chart?purpose=direct_care", WebJson);
        Assert.NotNull(chart);
        Assert.Equal("CHART-A-0001", chart.ChartRef);
        Assert.False(string.IsNullOrWhiteSpace(chart.AllergyContext.Status));
        Assert.False(string.IsNullOrWhiteSpace(chart.AllergyContext.Source));
        Assert.False(string.IsNullOrWhiteSpace(chart.AllergyContext.VerificationState));
        Assert.NotEmpty(chart.Disclaimers);
    }

    private async Task<(HttpClient Client, Guid PatientIdentityId)> RegisterPatientWithClinic1GrantAsync(string prefix)
    {
        var client = _factory.CreateClient();
        var loginName = $"{prefix}.{Guid.NewGuid():N}"[..24];
        const string password = "PatientChart#2026!";

        var regResp = await client.PostAsJsonAsync("/api/v1/auth/patients/register", new
        {
            login = loginName,
            fullName = $"Patient {prefix}",
            password
        });
        regResp.EnsureSuccessStatusCode();
        var regPayload = await regResp.Content.ReadFromJsonAsync<RegisterPatientResponse>(WebJson);
        Assert.NotNull(regPayload);

        var loginResp = await client.PostAsJsonAsync("/api/v1/auth/login", new { login = loginName, password });
        loginResp.EnsureSuccessStatusCode();
        var login = await loginResp.Content.ReadFromJsonAsync<LoginResponse>(WebJson);
        Assert.NotNull(login);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<DentalPracticeDbContext>();
            db.ClinicPatientGrants.Add(new ClinicPatientGrant
            {
                Id = Guid.NewGuid(),
                ClinicId = 1,
                PatientIdentityId = regPayload.PatientIdentityId,
                Status = ClinicPatientGrantStatus.Active,
                GrantedAtUtc = DateTimeOffset.UtcNow
            });
            await db.SaveChangesAsync();
        }

        return (client, regPayload.PatientIdentityId);
    }

    private async Task<HttpClient> LoginStaffClientAsync(string login)
    {
        var client = _factory.CreateClient();
        var resp = await client.PostAsJsonAsync("/api/v1/auth/login", new { login, password = SyntheticFixtures.DemoPassword });
        resp.EnsureSuccessStatusCode();
        var payload = await resp.Content.ReadFromJsonAsync<LoginResponse>(WebJson);
        Assert.NotNull(payload);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", payload.AccessToken);
        return client;
    }

    private static async Task<PatientDemographicsDto> RegisterClinicPatientAsync(
        HttpClient receptionClient,
        int clinicId,
        string chartRef,
        string fullName,
        Guid patientIdentityId)
    {
        var resp = await receptionClient.PostAsJsonAsync(
            "/api/v1/clinic-patients?purpose=operational_registration",
            new RegisterClinicPatientRequest(clinicId, chartRef, fullName, new DateOnly(1990, 1, 15), "555-0190", patientIdentityId, "operational_registration"));
        resp.EnsureSuccessStatusCode();
        var dto = await resp.Content.ReadFromJsonAsync<PatientDemographicsDto>(WebJson);
        Assert.NotNull(dto);
        return dto;
    }

    private static async Task<CareGrantDto> CreateCareGrantAsync(
        HttpClient adminClient,
        int clinicId,
        Guid patientRegistrationId,
        Guid dentistProfileId)
    {
        var resp = await adminClient.PostAsJsonAsync(
            $"/api/v1/clinics/{clinicId}/care-grants",
            new CreateCareGrantRequest(patientRegistrationId, dentistProfileId, "direct_care"));
        resp.EnsureSuccessStatusCode();
        var dto = await resp.Content.ReadFromJsonAsync<CareGrantDto>(WebJson);
        Assert.NotNull(dto);
        return dto;
    }

    private async Task<Guid> GetDentistProfileIdAsync(int clinicId, string login)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<DentalPracticeDbContext>();
        var normalized = login.ToUpperInvariant();
        var profile = await db.DentistProfiles
            .AsNoTracking()
            .FirstAsync(d => d.ClinicId == clinicId && d.Principal!.NormalizedUserName == normalized);
        return profile.Id;
    }

    private static void AssertDenied(HttpResponseMessage resp)
    {
        Assert.True(resp.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.NotFound, $"Unexpected {resp.StatusCode}");
    }
}
