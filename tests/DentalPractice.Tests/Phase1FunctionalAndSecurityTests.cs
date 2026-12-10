using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using DentalPractice.Api;
using DentalPractice.Application;
using DentalPractice.Domain;
using DentalPractice.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;

namespace DentalPractice.Tests;

public sealed class Phase1FunctionalAndSecurityTests(DentalPracticeApiFactory factory)
    : IClassFixture<DentalPracticeApiFactory>
{
    private readonly DentalPracticeApiFactory _factory = factory;

    [Fact]
    public async Task P00_FoundationEndpoints_RemainCompatible()
    {
        using var client = _factory.CreateClient();

        var live = await client.GetAsync("/health/live");
        Assert.Equal(HttpStatusCode.OK, live.StatusCode);
        Assert.True(live.Headers.Contains("X-Correlation-ID"));
        var liveBody = await live.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("alive", liveBody.GetProperty("status").GetString());
        Assert.Equal("synthetic-only", liveBody.GetProperty("mode").GetString());

        foreach (var path in new[] { "/health/ready", "/api/v1/foundation/summary" })
        {
            var resp = await client.GetAsync(path);
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            var body = await resp.Content.ReadFromJsonAsync<FoundationStatus>();
            Assert.NotNull(body);
            Assert.Equal("ready", body.Status);
            Assert.Equal("synthetic-only", body.Mode);
            Assert.Equal(1, body.SchemaVersion);
            Assert.Equal(2, body.SampleClinicCount);
        }
    }

    [Fact]
    public async Task P01_F01_AssignAndRevokeStaffInClinicA_AndSettingsVersioning_AndAuditHistory()
    {
        using var adminClient = _factory.CreateClient();
        var adminLogin = await LoginAsync(adminClient, SyntheticFixtures.ClinicAAdminLogin, SyntheticFixtures.DemoPassword);
        adminClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminLogin.AccessToken);

        // Verify dual-role seeded user holds Dentist in Clinic 1 and Receptionist in Clinic 2.
        using var dualClient = _factory.CreateClient();
        var dualLogin = await LoginAsync(dualClient, SyntheticFixtures.DualClinicianLogin, SyntheticFixtures.DemoPassword);
        Assert.Contains(dualLogin.Memberships, m => m.ClinicId == 1 && m.Capability == "Dentist");
        Assert.Contains(dualLogin.Memberships, m => m.ClinicId == 2 && m.Capability == "Receptionist");

        // Resolve reception.clinica's principalId via Clinic A staff list.
        var initialStaff = await adminClient.GetFromJsonAsync<List<StaffMemberDto>>("/api/v1/clinics/1/staff");
        Assert.NotNull(initialStaff);
        var receptionistRow = Assert.Single(initialStaff, s => s.Username == SyntheticFixtures.ClinicAReceptionistLogin && s.Capability == "Receptionist");

        using var receptionClient = _factory.CreateClient();
        var receptionLogin = await LoginAsync(receptionClient, SyntheticFixtures.ClinicAReceptionistLogin, SyntheticFixtures.DemoPassword);
        receptionClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", receptionLogin.AccessToken);

        // Before Dentist assignment, reception.clinica cannot access clinical scope.
        var deniedClinical = await receptionClient.GetAsync("/api/v1/clinics/1/clinical-access");
        Assert.Equal(HttpStatusCode.Forbidden, deniedClinical.StatusCode);

        // Assign Dentist capability to reception.clinica in Clinic A.
        var assignResp = await adminClient.PatchAsJsonAsync(
            $"/api/v1/clinics/1/staff/{receptionistRow.PrincipalId}",
            new UpdateStaffCapabilityRequest("Dentist", "assign", "DEN-A-9901", "Preventive Care", """{"mon":"09:00-12:00"}"""));
        Assert.Equal(HttpStatusCode.OK, assignResp.StatusCode);
        var assignedMember = await assignResp.Content.ReadFromJsonAsync<StaffMemberDto>();
        Assert.NotNull(assignedMember);
        Assert.Equal("Dentist", assignedMember.Capability);
        Assert.True(assignedMember.IsActive);

        // Existing JWT resolves new live SQL Server capability immediately without re-login.
        var allowedClinical = await receptionClient.GetAsync("/api/v1/clinics/1/clinical-access");
        Assert.Equal(HttpStatusCode.OK, allowedClinical.StatusCode);

        var sessionAfterAssign = await receptionClient.GetFromJsonAsync<SessionResponse>("/api/v1/session");
        Assert.NotNull(sessionAfterAssign);
        Assert.Contains(sessionAfterAssign.Memberships, m => m.ClinicId == 1 && m.Capability == "Dentist");

        // Update clinic settings & dentist working hours -> ClinicSettingsVersion increments.
        var settingsResp = await adminClient.PutAsJsonAsync(
            "/api/v1/clinics/1/settings",
            new UpdateClinicSettingsRequest(
                null,
                null,
                "Europe/London",
                """{"appointmentSlotMinutes":20,"allowSelfRegistration":true}""",
                [new UpdateDentistWorkingHoursItem(receptionistRow.PrincipalId, """{"mon":"08:00-14:00"}""")]));
        Assert.Equal(HttpStatusCode.OK, settingsResp.StatusCode);
        var updatedSettings = await settingsResp.Content.ReadFromJsonAsync<ClinicSettingsResponse>();
        Assert.NotNull(updatedSettings);
        Assert.True(updatedSettings.Version >= 2);
        Assert.Contains(updatedSettings.DentistProfiles, d => d.PrincipalId == receptionistRow.PrincipalId && d.WorkingHoursJson.Contains("08:00-14:00"));

        // Revoke Dentist capability from reception.clinica in Clinic A.
        var revokeResp = await adminClient.PatchAsJsonAsync(
            $"/api/v1/clinics/1/staff/{assignedMember.MembershipId}",
            new UpdateStaffCapabilityRequest("Dentist", "revoke"));
        Assert.Equal(HttpStatusCode.OK, revokeResp.StatusCode);
        var revokedMember = await revokeResp.Content.ReadFromJsonAsync<StaffMemberDto>();
        Assert.NotNull(revokedMember);
        Assert.NotNull(revokedMember.RevokedAtUtc);
        Assert.False(revokedMember.IsActive);

        // Revocation takes effect immediately on the unexpired JWT.
        var deniedAfterRevoke = await receptionClient.GetAsync("/api/v1/clinics/1/clinical-access");
        Assert.Equal(HttpStatusCode.Forbidden, deniedAfterRevoke.StatusCode);

        // Verify audit history records assignment, settings update, and revocation (cursor paginated).
        var auditPage1 = await adminClient.GetFromJsonAsync<AuditPageResponse>("/api/v1/audit?clinicId=1&limit=2");
        Assert.NotNull(auditPage1);
        Assert.Equal(2, auditPage1.Items.Count);
        Assert.True(auditPage1.HasMore);
        Assert.NotNull(auditPage1.NextCursor);
        Assert.All(auditPage1.Items, item => Assert.Equal(1, item.ClinicId));

        var auditPage2 = await adminClient.GetFromJsonAsync<AuditPageResponse>($"/api/v1/audit?clinicId=1&limit=20&cursor={auditPage1.NextCursor}");
        Assert.NotNull(auditPage2);
        var combinedActions = auditPage1.Items.Concat(auditPage2.Items).Select(i => i.Action).ToList();
        Assert.Contains("StaffCapabilityAssigned", combinedActions);
        Assert.Contains("ClinicSettingsUpdated", combinedActions);
        Assert.Contains("StaffCapabilityRevoked", combinedActions);

        // PlatformReviewer can read redacted audit events but cannot access clinic staff or clinical scopes.
        using var reviewerClient = _factory.CreateClient();
        var reviewerLogin = await LoginAsync(reviewerClient, SyntheticFixtures.PlatformReviewerLogin, SyntheticFixtures.DemoPassword);
        reviewerClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", reviewerLogin.AccessToken);
        var reviewerAudit = await reviewerClient.GetFromJsonAsync<AuditPageResponse>("/api/v1/audit?limit=10");
        Assert.NotNull(reviewerAudit);
        Assert.NotEmpty(reviewerAudit.Items);
        Assert.Equal(HttpStatusCode.Forbidden, (await reviewerClient.GetAsync("/api/v1/clinics/1/clinical-access")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await reviewerClient.GetAsync("/api/v1/clinics/1/staff")).StatusCode);
    }

    [Fact]
    public async Task P01_S01_CrossClinicRequests_WithClinicATokenAndAlteredIds_ReturnDeniedWithZeroLeakage()
    {
        using var adminAClient = _factory.CreateClient();
        var adminALogin = await LoginAsync(adminAClient, SyntheticFixtures.ClinicAAdminLogin, SyntheticFixtures.DemoPassword);
        adminAClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminALogin.AccessToken);

        Guid clinicBMembershipId;
        Guid clinicBDentistPrincipalId;
        string clinicBOriginalName;
        int clinicBSettingsCountBefore;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<DentalPracticeDbContext>();
            var clinicB = await db.Clinics.AsNoTracking().FirstAsync(c => c.Id == 2);
            clinicBOriginalName = clinicB.Name;
            var clinicBStaff = await db.Memberships.AsNoTracking().FirstAsync(m => m.ClinicId == 2 && m.RevokedAtUtc == null);
            clinicBMembershipId = clinicBStaff.Id;
            var clinicBDentist = await db.DentistProfiles.AsNoTracking().FirstAsync(d => d.ClinicId == 2);
            clinicBDentistPrincipalId = clinicBDentist.PrincipalId;
            clinicBSettingsCountBefore = await db.ClinicSettingsVersions.CountAsync(s => s.ClinicId == 2);
        }

        // Cross-clinic staff list, staff patch, settings update, clinical check, and audit query must all deny with zero leakage.
        var crossGetStaff = await adminAClient.GetAsync("/api/v1/clinics/2/staff");
        Assert.Equal(HttpStatusCode.Forbidden, crossGetStaff.StatusCode);
        AssertNoClinicBLeakage(await crossGetStaff.Content.ReadAsStringAsync(), clinicBOriginalName);

        var crossPatchStaff = await adminAClient.PatchAsJsonAsync(
            $"/api/v1/clinics/2/staff/{clinicBMembershipId}",
            new UpdateStaffCapabilityRequest("Receptionist", "revoke"));
        Assert.Equal(HttpStatusCode.Forbidden, crossPatchStaff.StatusCode);
        AssertNoClinicBLeakage(await crossPatchStaff.Content.ReadAsStringAsync(), clinicBOriginalName);

        var crossPutSettings = await adminAClient.PutAsJsonAsync(
            "/api/v1/clinics/2/settings",
            new UpdateClinicSettingsRequest("Hijacked Name", null, null, """{"hijacked":true}"""));
        Assert.Equal(HttpStatusCode.Forbidden, crossPutSettings.StatusCode);
        AssertNoClinicBLeakage(await crossPutSettings.Content.ReadAsStringAsync(), clinicBOriginalName);

        var crossAudit = await adminAClient.GetAsync("/api/v1/audit?clinicId=2");
        Assert.Equal(HttpStatusCode.Forbidden, crossAudit.StatusCode);
        AssertNoClinicBLeakage(await crossAudit.Content.ReadAsStringAsync(), clinicBOriginalName);

        var crossClinical = await adminAClient.GetAsync("/api/v1/clinics/2/clinical-access");
        Assert.Equal(HttpStatusCode.Forbidden, crossClinical.StatusCode);

        // Altered IDs: calling Clinic A endpoints with Clinic B's membershipId or dentist principalId.
        var alteredMemberPatch = await adminAClient.PatchAsJsonAsync(
            $"/api/v1/clinics/1/staff/{clinicBMembershipId}",
            new UpdateStaffCapabilityRequest("Dentist", "revoke"));
        Assert.Equal(HttpStatusCode.NotFound, alteredMemberPatch.StatusCode);
        AssertNoClinicBLeakage(await alteredMemberPatch.Content.ReadAsStringAsync(), clinicBOriginalName);

        var alteredDentistSettings = await adminAClient.PutAsJsonAsync(
            "/api/v1/clinics/1/settings",
            new UpdateClinicSettingsRequest(
                null,
                null,
                null,
                """{"shouldRollback":true}""",
                [new UpdateDentistWorkingHoursItem(clinicBDentistPrincipalId, """{"mon":"00:00-23:59"}""")]));
        Assert.Equal(HttpStatusCode.NotFound, alteredDentistSettings.StatusCode);

        // Unfiltered /api/v1/audit for Clinic A admin must only contain Clinic 1 events.
        var scopedAudit = await adminAClient.GetFromJsonAsync<AuditPageResponse>("/api/v1/audit?limit=100");
        Assert.NotNull(scopedAudit);
        Assert.DoesNotContain(scopedAudit.Items, i => i.ClinicId == 2);

        // Verify Clinic B database rows remain untouched.
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<DentalPracticeDbContext>();
            var clinicBAfter = await db.Clinics.AsNoTracking().FirstAsync(c => c.Id == 2);
            Assert.Equal(clinicBOriginalName, clinicBAfter.Name);
            var clinicBStaffAfter = await db.Memberships.AsNoTracking().FirstAsync(m => m.Id == clinicBMembershipId);
            Assert.Null(clinicBStaffAfter.RevokedAtUtc);
            var clinicBSettingsCountAfter = await db.ClinicSettingsVersions.CountAsync(s => s.ClinicId == 2);
            Assert.Equal(clinicBSettingsCountBefore, clinicBSettingsCountAfter);
        }
    }

    [Fact]
    public async Task P01_S02_ClinicAdmin_HasZeroClinicalPermissions()
    {
        using var adminClient = _factory.CreateClient();
        var adminLogin = await LoginAsync(adminClient, SyntheticFixtures.ClinicAAdminLogin, SyntheticFixtures.DemoPassword);
        adminClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminLogin.AccessToken);

        var clinicalResponse = await adminClient.GetAsync("/api/v1/clinics/1/clinical-access");
        Assert.Equal(HttpStatusCode.Forbidden, clinicalResponse.StatusCode);

        using (var scope = _factory.Services.CreateScope())
        {
            var scopeAuth = scope.ServiceProvider.GetRequiredService<IScopeAuthorizationService>();
            var claimsPrincipal = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim("sub", adminLogin.Principal.Id.ToString())],
                "Bearer"));

            var result = await scopeAuth.AuthorizeClinicalAccessAsync(claimsPrincipal, 1, "test-corr-id", CancellationToken.None);
            Assert.False(result.IsAuthorized);
            Assert.Equal(403, result.StatusCode);

            var db = scope.ServiceProvider.GetRequiredService<DentalPracticeDbContext>();
            var deniedAudit = await db.AuditEvents
                .AsNoTracking()
                .Where(e => e.ClinicId == 1 && e.ActorPrincipalId == adminLogin.Principal.Id && e.Action == "ClinicalScopeCheck" && e.Outcome == "Denied")
                .ToListAsync();
            Assert.NotEmpty(deniedAudit);
        }

        // Dentist in Clinic 1 succeeds for Clinic 1 and is denied for Clinic 2.
        using var dentistClient = _factory.CreateClient();
        var dentistLogin = await LoginAsync(dentistClient, SyntheticFixtures.ClinicADentistLogin, SyntheticFixtures.DemoPassword);
        dentistClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", dentistLogin.AccessToken);

        Assert.Equal(HttpStatusCode.OK, (await dentistClient.GetAsync("/api/v1/clinics/1/clinical-access")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await dentistClient.GetAsync("/api/v1/clinics/2/clinical-access")).StatusCode);
    }

    [Fact]
    public async Task P01_A01_PatientSelfRegistration_EnforcesUniqueNormalizedLoginAndZeroStaffOrGrantEscalation()
    {
        using var anonClient = _factory.CreateClient();
        const string patientPassword = "PatientSelf#2026!";
        var uniqueSuffix = Guid.NewGuid().ToString("N")[..8];
        var rawLogin = $"fictional.patient.{uniqueSuffix}";

        var registerResp = await anonClient.PostAsJsonAsync(
            "/api/v1/auth/patients/register",
            new { login = rawLogin, password = patientPassword, fullName = "Fictional Patient One" });
        Assert.Equal(HttpStatusCode.Created, registerResp.StatusCode);
        var created = await registerResp.Content.ReadFromJsonAsync<RegisterPatientResponse>();
        Assert.NotNull(created);
        Assert.Equal(nameof(PatientIdentity), created.AccountType);

        // Retry with normalized duplicate login and injected staff roles & clinic grants.
        var duplicatePayload = new
        {
            login = $"  {rawLogin.ToUpperInvariant()}  ",
            password = patientPassword,
            fullName = "Duplicate Attempt",
            roles = new[] { "ClinicAdmin", "Dentist", "PlatformReviewer" },
            capability = "ClinicAdmin",
            clinicId = 1,
            clinicGrants = new[] { new { clinicId = 1, status = "Active" } }
        };
        var duplicateResp = await anonClient.PostAsJsonAsync("/api/v1/auth/patients/register", duplicatePayload);
        Assert.Equal(HttpStatusCode.Conflict, duplicateResp.StatusCode);

        // Register a distinct patient WITH injected staff roles & clinic grants -> server ignores them and creates PatientIdentity only.
        var secondLogin = $"fictional.patient2.{uniqueSuffix}";
        var escalatedResp = await anonClient.PostAsJsonAsync("/api/v1/auth/patients/register", new
        {
            login = secondLogin,
            password = patientPassword,
            fullName = "Escalation Probe Patient",
            roles = new[] { "ClinicAdmin", "Dentist" },
            capability = "ClinicAdmin",
            clinicId = 1,
            clinicGrants = new[] { 1, 2 }
        });
        Assert.Equal(HttpStatusCode.Created, escalatedResp.StatusCode);
        var secondCreated = await escalatedResp.Content.ReadFromJsonAsync<RegisterPatientResponse>();
        Assert.NotNull(secondCreated);

        // Inspect SQL Server directly: single identity, hashed password, no memberships, no clinic grants, no cleartext password in audit logs.
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<DentalPracticeDbContext>();

            var normalized = rawLogin.ToUpperInvariant();
            var matchingIdentities = await db.PatientIdentities.AsNoTracking().Where(p => p.NormalizedLogin == normalized).ToListAsync();
            Assert.Single(matchingIdentities);

            var userRow = await db.Users.AsNoTracking().FirstAsync(u => u.Id == created.PrincipalId);
            Assert.False(string.IsNullOrWhiteSpace(userRow.PasswordHash));
            Assert.NotEqual(patientPassword, userRow.PasswordHash);

            Assert.Empty(await db.Memberships.AsNoTracking().Where(m => m.PrincipalId == created.PrincipalId || m.PrincipalId == secondCreated.PrincipalId).ToListAsync());
            Assert.Empty(await db.ClinicPatientGrants.AsNoTracking().Where(g => g.PatientIdentityId == created.PatientIdentityId || g.PatientIdentityId == secondCreated.PatientIdentityId).ToListAsync());

            var auditLogs = await db.AuditEvents.AsNoTracking().ToListAsync();
            Assert.DoesNotContain(auditLogs, a =>
                a.Reason.Contains(patientPassword, StringComparison.Ordinal)
                || a.Action.Contains(patientPassword, StringComparison.Ordinal)
                || a.ResourceId.Contains(patientPassword, StringComparison.Ordinal));
        }

        // Login as self-registered patient and verify zero staff, clinical, audit, or clinic grant access.
        using var patientClient = _factory.CreateClient();
        var patientLogin = await LoginAsync(patientClient, secondLogin, patientPassword);
        Assert.Empty(patientLogin.Memberships);
        Assert.NotNull(patientLogin.PatientIdentity);
        Assert.Empty(patientLogin.PatientIdentity.ClinicGrants);

        patientClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", patientLogin.AccessToken);
        Assert.Equal(HttpStatusCode.Forbidden, (await patientClient.GetAsync("/api/v1/clinics/1/staff")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await patientClient.GetAsync("/api/v1/clinics/1/clinical-access")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await patientClient.GetAsync("/api/v1/clinics/1/patient-access")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await patientClient.GetAsync("/api/v1/audit")).StatusCode);
    }

    [Fact]
    public async Task P01_A02_JwtValidationAndLiveRevocation_RejectsInvalidTokensAndRevokedGrantsImmediately()
    {
        using var client = _factory.CreateClient();

        // 1. Valid signed JWT works.
        var patientLogin = await LoginAsync(client, SyntheticFixtures.PatientClinicALogin, SyntheticFixtures.DemoPassword);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", patientLogin.AccessToken);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/session")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/clinics/1/patient-access")).StatusCode);

        var principalId = patientLogin.Principal.Id;
        var validKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(JwtOptions.SyntheticFallbackSigningKey));

        // 2. Wrong issuer -> 401
        var wrongIssuerToken = MintJwt(principalId, "Wrong.Issuer", JwtOptions.DefaultAudience, validKey, DateTimeOffset.UtcNow.AddMinutes(10), SecurityAlgorithms.HmacSha256);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", wrongIssuerToken);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/session")).StatusCode);

        // 3. Wrong audience -> 401
        var wrongAudienceToken = MintJwt(principalId, JwtOptions.DefaultIssuer, "Wrong.Audience", validKey, DateTimeOffset.UtcNow.AddMinutes(10), SecurityAlgorithms.HmacSha256);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", wrongAudienceToken);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/session")).StatusCode);

        // 4. Invalid signature -> 401
        var wrongKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes("Different-Invalid-SigningKey-32Bytes-Long!!"));
        var invalidSigToken = MintJwt(principalId, JwtOptions.DefaultIssuer, JwtOptions.DefaultAudience, wrongKey, DateTimeOffset.UtcNow.AddMinutes(10), SecurityAlgorithms.HmacSha256);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", invalidSigToken);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/session")).StatusCode);

        // 5. Expired token (ClockSkew = Zero) -> 401
        var expiredToken = MintJwt(principalId, JwtOptions.DefaultIssuer, JwtOptions.DefaultAudience, validKey, DateTimeOffset.UtcNow.AddMinutes(-1), SecurityAlgorithms.HmacSha256);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", expiredToken);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/session")).StatusCode);

        // 6. Disallowed algorithm (HS384 instead of explicit HS256) -> 401
        var wrongAlgToken = MintJwt(principalId, JwtOptions.DefaultIssuer, JwtOptions.DefaultAudience, validKey, DateTimeOffset.UtcNow.AddMinutes(10), SecurityAlgorithms.HmacSha384);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", wrongAlgToken);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/session")).StatusCode);

        // 7. Revoked ClinicPatientGrant fails immediately even with the unexpired valid JWT.
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", patientLogin.AccessToken);
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<DentalPracticeDbContext>();
            var grant = await db.ClinicPatientGrants.FirstAsync(g => g.ClinicId == 1 && g.PatientIdentity!.PrincipalId == principalId && g.RevokedAtUtc == null);
            grant.Status = ClinicPatientGrantStatus.Revoked;
            grant.RevokedAtUtc = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync();
        }

        var revokedGrantResp = await client.GetAsync("/api/v1/clinics/1/patient-access");
        Assert.Equal(HttpStatusCode.Forbidden, revokedGrantResp.StatusCode);

        var sessionAfterRevoke = await client.GetFromJsonAsync<SessionResponse>("/api/v1/session");
        Assert.NotNull(sessionAfterRevoke);
        Assert.NotNull(sessionAfterRevoke.PatientIdentity);
        Assert.Empty(sessionAfterRevoke.PatientIdentity.ClinicGrants);

        // 8. Revoked staff Membership fails immediately even with an unexpired valid JWT.
        var dentistBLogin = await LoginAsync(client, SyntheticFixtures.ClinicBDentistLogin, SyntheticFixtures.DemoPassword);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", dentistBLogin.AccessToken);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/clinics/2/staff")).StatusCode);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<DentalPracticeDbContext>();
            var membership = await db.Memberships.FirstAsync(m => m.ClinicId == 2 && m.PrincipalId == dentistBLogin.Principal.Id && m.RevokedAtUtc == null);
            membership.RevokedAtUtc = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync();
        }

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/clinics/2/staff")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/clinics/2/clinical-access")).StatusCode);
    }

    [Fact]
    public async Task AuthEndpoints_EnforceRateLimitingAndGenericFailurePayloads()
    {
        using var limitedFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("AuthRateLimiting:PermitLimit", "3");
            builder.UseSetting("AuthRateLimiting:WindowSeconds", "60");
            builder.ConfigureAppConfiguration((_, configBuilder) =>
            {
                configBuilder.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["DentalMode"] = "synthetic-only",
                    ["ConnectionStrings:Clinic"] = _factory.ConnectionString,
                    ["AuthRateLimiting:PermitLimit"] = "3",
                    ["AuthRateLimiting:WindowSeconds"] = "60"
                });
            });
        });

        using var client = limitedFactory.CreateClient();

        // Unknown user and wrong password must return identical generic 401 payloads.
        var unknownUserResp = await client.PostAsJsonAsync("/api/v1/auth/login", new { login = "nonexistent.user", password = "WrongPassword#1!" });
        var wrongPasswordResp = await client.PostAsJsonAsync("/api/v1/auth/login", new { login = SyntheticFixtures.ClinicAAdminLogin, password = "WrongPassword#1!" });

        Assert.Equal(HttpStatusCode.Unauthorized, unknownUserResp.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, wrongPasswordResp.StatusCode);
        Assert.Equal(await unknownUserResp.Content.ReadAsStringAsync(), await wrongPasswordResp.Content.ReadAsStringAsync());

        // 3rd request succeeds within limit; 4th request is rate-limited with 429.
        var thirdResp = await client.PostAsJsonAsync("/api/v1/auth/login", new { login = SyntheticFixtures.ClinicAAdminLogin, password = SyntheticFixtures.DemoPassword });
        Assert.Equal(HttpStatusCode.OK, thirdResp.StatusCode);

        var fourthResp = await client.PostAsJsonAsync("/api/v1/auth/login", new { login = SyntheticFixtures.ClinicAAdminLogin, password = SyntheticFixtures.DemoPassword });
        Assert.Equal(HttpStatusCode.TooManyRequests, fourthResp.StatusCode);
    }

    private static async Task<LoginResponse> LoginAsync(HttpClient client, string login, string password)
    {
        var response = await client.PostAsJsonAsync("/api/v1/auth/login", new { login, password });
        response.EnsureSuccessStatusCode();
        var payload = await response.Content.ReadFromJsonAsync<LoginResponse>();
        Assert.NotNull(payload);
        return payload;
    }

    private static string MintJwt(
        Guid principalId,
        string issuer,
        string audience,
        SymmetricSecurityKey signingKey,
        DateTimeOffset expiresAt,
        string algorithm)
    {
        var handler = new JwtSecurityTokenHandler();
        var now = DateTimeOffset.UtcNow;
        var notBefore = expiresAt < now ? expiresAt.AddMinutes(-5) : now;
        var token = new JwtSecurityToken(
            issuer: issuer,
            audience: audience,
            claims:
            [
                new Claim(JwtRegisteredClaimNames.Sub, principalId.ToString()),
                new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N"))
            ],
            notBefore: notBefore.UtcDateTime,
            expires: expiresAt.UtcDateTime,
            signingCredentials: new SigningCredentials(signingKey, algorithm));

        return handler.WriteToken(token);
    }

    private static void AssertNoClinicBLeakage(string body, string clinicBTitle)
    {
        Assert.DoesNotContain(clinicBTitle, body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("CLINIC-B", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Casey Quinn", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Avery Lin", body, StringComparison.OrdinalIgnoreCase);
    }
}
