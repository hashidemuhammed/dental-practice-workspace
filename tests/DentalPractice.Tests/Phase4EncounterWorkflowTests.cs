using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DentalPractice.Application;
using DentalPractice.Api.HostedServices;
using DentalPractice.Domain;
using DentalPractice.Infrastructure;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace DentalPractice.Tests;

public sealed class Phase4EncounterWorkflowTests(DentalPracticeApiFactory factory)
    : IClassFixture<DentalPracticeApiFactory>
{
    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task P04_UnauthenticatedMutations_AreDeniedWithZeroEncounterMutation()
    {
        using var client = factory.CreateClient();
        var countsBefore = await WorkflowCountsAsync();
        var response = await client.PostAsJsonAsync("/api/v1/encounters", new
        {
            clinicId = 1,
            patientRegistrationId = Guid.NewGuid(),
            findings = "Synthetic academic encounter",
            patientInstructions = "Synthetic academic instructions"
        });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<DentalPracticeDbContext>();
        Assert.Equal(countsBefore[0], await db.Encounters.CountAsync());
        Assert.Equal(countsBefore[2], await db.PrescriptionDrafts.CountAsync());
        Assert.Equal(countsBefore[5], await db.ApprovalSnapshots.CountAsync());
    }

    [Fact]
    public async Task P04_MigrationCreatesEncounterWorkflowTablesAndImmutableSnapshotTrigger()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<DentalPracticeDbContext>();

        await db.Database.OpenConnectionAsync();
        await using var command = db.Database.GetDbConnection().CreateCommand();
        command.CommandText = """
            SELECT COUNT(*) FROM INFORMATION_SCHEMA.TABLES
            WHERE TABLE_NAME IN ('Encounters','EncounterRevisions','PrescriptionDrafts','ClinicianMedicationLines',
                                 'PrescriptionValidationFlags','ApprovalSnapshots','AmendmentLinks');
            """;
        Assert.Equal(7, Convert.ToInt32(await command.ExecuteScalarAsync()));

        command.CommandText = "SELECT COUNT(*) FROM sys.triggers WHERE name = 'TR_ApprovalSnapshots_Immutable';";
        Assert.Equal(1, Convert.ToInt32(await command.ExecuteScalarAsync()));
    }

    [Fact]
    public async Task P05_I01_MigrationCreatesPrivateDocumentTablesAndAppendOnlyAuditTriggers()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<DentalPracticeDbContext>();
        await db.Database.OpenConnectionAsync();
        await using var command = db.Database.GetDbConnection().CreateCommand();
        command.CommandText = """
            SELECT COUNT(*) FROM INFORMATION_SCHEMA.TABLES
            WHERE TABLE_NAME IN ('DocumentAssets','DocumentRenderJobs','AccessAudits');
            """;
        Assert.Equal(3, Convert.ToInt32(await command.ExecuteScalarAsync()));

        command.CommandText = """
            SELECT COUNT(*) FROM sys.triggers
            WHERE name IN ('TR_DocumentAssets_Immutable','TR_DocumentAssets_ClinicScope',
                           'TR_DocumentRenderJobs_AppendOnly','TR_AccessAudits_AppendOnly');
            """;
        Assert.Equal(4, Convert.ToInt32(await command.ExecuteScalarAsync()));
    }

    [Fact]
    public async Task P04_F01_DentistAuthorsReviewsAndApproves_ExactScopeAuditAndSnapshotAreImmutable()
    {
        using var dentist = await LoginClientAsync(SyntheticFixtures.ClinicADentistLogin);
        var (registrationId, grantId) = await SeededRegistrationScopeAsync();
        var secretNote = $"NoteSecret-{Guid.NewGuid():N}";
        var secretInstruction = $"InstructionSecret-{Guid.NewGuid():N}";
        var secretReason = $"ReasonSecret-{Guid.NewGuid():N}";
        var secretMedication = $"MedicationSecret-{Guid.NewGuid():N}";
        var secretDose = $"DoseSecret-{Guid.NewGuid():N}";
        var auditStart = DateTimeOffset.UtcNow;

        var createBody = new CreateEncounterRequest(1, registrationId, secretNote, secretInstruction);
        var createKey = NewKey();
        using var createFirst = await SendMutationAsync(dentist, HttpMethod.Post, "/api/v1/encounters", createBody, createKey);
        using var createReplay = await SendMutationAsync(dentist, HttpMethod.Post, "/api/v1/encounters", createBody, createKey);
        Assert.Equal(HttpStatusCode.Created, createFirst.StatusCode);
        Assert.Equal(HttpStatusCode.Created, createReplay.StatusCode);
        var createJson = await createFirst.Content.ReadAsStringAsync();
        Assert.Equal(createJson, await createReplay.Content.ReadAsStringAsync());
        var encounter = JsonSerializer.Deserialize<EncounterDto>(createJson, WebJson)!;
        Assert.Equal(registrationId, encounter.PatientRegistrationId);
        Assert.Equal(grantId, encounter.CareGrantId);
        Assert.Equal(encounter.OwningDentistId, encounter.Revisions.Single().AuthorDentistId);

        var revisionRequest = new CreateRevisionRequest(encounter.Version, secretNote, secretInstruction, secretReason);
        using var revisionResponse = await SendMutationAsync(dentist, HttpMethod.Post, $"/api/v1/encounters/{encounter.Id}/revisions", revisionRequest, NewKey());
        Assert.Equal(HttpStatusCode.Created, revisionResponse.StatusCode);
        encounter = (await revisionResponse.Content.ReadFromJsonAsync<EncounterDto>(WebJson))!;
        var revision = encounter.Revisions.OrderByDescending(x => x.RevisionNumber).First();

        var prescriptionRequest = new CreatePrescriptionRequest(encounter.Id, revision.Id, "ClinicianNotesSecret", [CompleteLine(secretMedication, secretDose)]);
        using var prescriptionResponse = await SendMutationAsync(dentist, HttpMethod.Post, "/api/v1/prescriptions", prescriptionRequest, NewKey());
        Assert.Equal(HttpStatusCode.Created, prescriptionResponse.StatusCode);
        encounter = (await prescriptionResponse.Content.ReadFromJsonAsync<EncounterDto>(WebJson))!;
        var prescription = Assert.Single(encounter.Prescriptions);

        using var reviewResponse = await SendMutationAsync(dentist, HttpMethod.Post, $"/api/v1/prescriptions/{prescription.Id}/review", new ReviewPrescriptionRequest(prescription.Version), NewKey());
        Assert.Equal(HttpStatusCode.OK, reviewResponse.StatusCode);
        encounter = (await reviewResponse.Content.ReadFromJsonAsync<EncounterDto>(WebJson))!;
        prescription = Assert.Single(encounter.Prescriptions);
        var approveKey = NewKey();
        using var approveResponse = await SendMutationAsync(dentist, HttpMethod.Post, $"/api/v1/prescriptions/{prescription.Id}/approve", new ApprovePrescriptionRequest(prescription.Version, prescription.ContentHash), approveKey);
        Assert.Equal(HttpStatusCode.OK, approveResponse.StatusCode);
        var approvedBody = await approveResponse.Content.ReadAsStringAsync();
        encounter = JsonSerializer.Deserialize<EncounterDto>(approvedBody, WebJson)!;
        var snapshot = Assert.Single(encounter.ApprovalSnapshots);
        Assert.Equal(revision.Id, snapshot.RevisionId);
        Assert.Equal(prescription.Id, snapshot.PrescriptionDraftId);
        Assert.Equal(encounter.OwningDentistId, snapshot.AuthorizedDentistId);
        Assert.Equal(encounter.CareGrantId, grantId);
        Assert.Equal(encounter.OwningDentistId, prescription.AuthorDentistId);

        using var exactApproveReplay = await SendMutationAsync(dentist, HttpMethod.Post, $"/api/v1/prescriptions/{prescription.Id}/approve", new ApprovePrescriptionRequest(prescription.Version, prescription.ContentHash), approveKey);
        Assert.Equal(HttpStatusCode.OK, exactApproveReplay.StatusCode);
        Assert.Equal(approvedBody, await exactApproveReplay.Content.ReadAsStringAsync());

        using (var alteredReplay = await SendMutationAsync(dentist, HttpMethod.Post, $"/api/v1/prescriptions/{prescription.Id}/approve", new ApprovePrescriptionRequest(prescription.Version, "altered-hash"), approveKey))
            Assert.Equal(HttpStatusCode.Conflict, alteredReplay.StatusCode);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<DentalPracticeDbContext>();
            var sql = db.Database.GetDbConnection();
            await db.Database.OpenConnectionAsync();
            foreach (var statement in new[]
            {
                "UPDATE ApprovalSnapshots SET ReviewedHash = ReviewedHash WHERE Id = @id",
                "DELETE FROM ApprovalSnapshots WHERE Id = @id"
            })
            {
                await using var command = sql.CreateCommand();
                command.CommandText = statement;
                var parameter = command.CreateParameter();
                parameter.ParameterName = "@id";
                parameter.Value = snapshot.Id;
                command.Parameters.Add(parameter);
                await Assert.ThrowsAsync<SqlException>(() => command.ExecuteNonQueryAsync());
            }

            var stillPresent = await db.ApprovalSnapshots.AsNoTracking().SingleAsync(x => x.Id == snapshot.Id);
            Assert.Equal(snapshot.ReviewedHash, stillPresent.ReviewedHash);

            var auditResourceIds = new[] { encounter.Id.ToString(), revision.Id.ToString(), prescription.Id.ToString(), snapshot.Id.ToString() };
            var auditRows = await db.AuditEvents.AsNoTracking()
                .Where(x => x.OccurredAtUtc >= auditStart && auditResourceIds.Contains(x.ResourceId))
                .ToListAsync();
            Assert.Equal(5, auditRows.Count);
            var allAuditText = string.Join("|", auditRows.SelectMany(x => new[] { x.Action, x.ResourceType, x.ResourceId, x.Outcome, x.Reason, x.CorrelationId }));
            Assert.DoesNotContain(secretNote, allAuditText, StringComparison.Ordinal);
            Assert.DoesNotContain(secretInstruction, allAuditText, StringComparison.Ordinal);
            Assert.DoesNotContain(secretReason, allAuditText, StringComparison.Ordinal);
            Assert.DoesNotContain(secretMedication, allAuditText, StringComparison.Ordinal);
            Assert.DoesNotContain(secretDose, allAuditText, StringComparison.Ordinal);

        }

        await SetCareGrantRevokedAsync(grantId, true);
        try
        {
            using var revokedReplay = await SendMutationAsync(dentist, HttpMethod.Post, $"/api/v1/prescriptions/{prescription.Id}/approve", new ApprovePrescriptionRequest(prescription.Version, prescription.ContentHash), approveKey);
            Assert.Equal(HttpStatusCode.Forbidden, revokedReplay.StatusCode);
        }
        finally
        {
            await SetCareGrantRevokedAsync(grantId, false);
        }
    }

    [Fact]
    public async Task P04_S01_PatientReceptionAndUnassignedDentist_AreDeniedWithoutMutationOrDraftLeakage()
    {
        using var dentist = await LoginClientAsync(SyntheticFixtures.ClinicADentistLogin);
        using var patient = await LoginClientAsync(SyntheticFixtures.PatientClinicALogin);
        using var reception = await LoginClientAsync(SyntheticFixtures.ClinicAReceptionistLogin);
        using var unassignedDentist = await LoginClientAsync(SyntheticFixtures.DualClinicianLogin);
        var (registrationId, _) = await SeededRegistrationScopeAsync();

        var encounter = await CreateEncounterAsync(dentist, registrationId, NewKey());
        var revision = encounter.Revisions.Single();
        var prescription = await CreatePrescriptionAsync(dentist, encounter, revision, CompleteLine());
        var revisionRequest = new CreateRevisionRequest(encounter.Version, "Denied revision", "Denied instructions");
        var prescriptionRequest = new CreatePrescriptionRequest(encounter.Id, revision.Id, "Denied notes", [CompleteLine()]);
        var draftRequest = new UpdatePrescriptionDraftRequest(prescription.Version, "Denied notes", [CompleteLine()]);
        var reviewRequest = new ReviewPrescriptionRequest(prescription.Version, "Denied reason");
        var approveRequest = new ApprovePrescriptionRequest(prescription.Version, "denied-hash");
        var amendRequest = new AmendPrescriptionRequest(prescription.Version, "Denied correction", "Denied findings", "Denied instructions", [CompleteLine()]);

        foreach (var caller in new[] { patient, reception, unassignedDentist })
        {
            var countsBefore = await WorkflowCountsAsync();
            using var create = await SendMutationAsync(caller, HttpMethod.Post, "/api/v1/encounters", new CreateEncounterRequest(1, registrationId, "Denied", "Denied"), NewKey());
            Assert.Equal(HttpStatusCode.Forbidden, create.StatusCode);
            using var revisionResponse = await SendMutationAsync(caller, HttpMethod.Post, $"/api/v1/encounters/{encounter.Id}/revisions", revisionRequest, NewKey());
            Assert.Equal(HttpStatusCode.Forbidden, revisionResponse.StatusCode);
            using var prescriptionResponse = await SendMutationAsync(caller, HttpMethod.Post, "/api/v1/prescriptions", prescriptionRequest, NewKey());
            Assert.Equal(HttpStatusCode.Forbidden, prescriptionResponse.StatusCode);
            using var draft = await SendMutationAsync(caller, HttpMethod.Put, $"/api/v1/prescriptions/{prescription.Id}/draft", draftRequest, NewKey());
            Assert.Equal(HttpStatusCode.Forbidden, draft.StatusCode);
            using var review = await SendMutationAsync(caller, HttpMethod.Post, $"/api/v1/prescriptions/{prescription.Id}/review", reviewRequest, NewKey());
            Assert.Equal(HttpStatusCode.Forbidden, review.StatusCode);
            using var reject = await SendMutationAsync(caller, HttpMethod.Post, $"/api/v1/prescriptions/{prescription.Id}/reject", reviewRequest, NewKey());
            Assert.Equal(HttpStatusCode.Forbidden, reject.StatusCode);
            using var approve = await SendMutationAsync(caller, HttpMethod.Post, $"/api/v1/prescriptions/{prescription.Id}/approve", approveRequest, NewKey());
            Assert.Equal(HttpStatusCode.Forbidden, approve.StatusCode);
            using var amend = await SendMutationAsync(caller, HttpMethod.Post, $"/api/v1/prescriptions/{prescription.Id}/amend", amendRequest, NewKey());
            Assert.Equal(HttpStatusCode.Forbidden, amend.StatusCode);

            using var patientRead = await caller.GetAsync($"/api/v1/encounters/{encounter.Id}");
            var patientBody = await patientRead.Content.ReadAsStringAsync();
            Assert.True(patientRead.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Forbidden);
            Assert.DoesNotContain("Denied findings", patientBody, StringComparison.Ordinal);
            Assert.DoesNotContain("ClinicianNotes", patientBody, StringComparison.Ordinal);
            var countsAfter = await WorkflowCountsAsync();
            Assert.Equal(countsBefore, countsAfter);
        }

        using var list = await patient.GetAsync($"/api/v1/encounters?clinicId=1&patientRegistrationId={registrationId}");
        Assert.Equal(HttpStatusCode.Forbidden, list.StatusCode);
    }

    [Fact]
    public async Task P04_F02_MissingRequiredField_IsReportedWithoutAutofillThenCanBeAuthoredAndApproved()
    {
        using var dentist = await LoginClientAsync(SyntheticFixtures.ClinicADentistLogin);
        var (registrationId, _) = await SeededRegistrationScopeAsync();
        var encounter = await CreateEncounterAsync(dentist, registrationId, NewKey());
        var revision = encounter.Revisions.Single();
        var incompleteLine = CompleteLine() with { Route = null };
        var prescription = await CreatePrescriptionAsync(dentist, encounter, revision, incompleteLine);

        using var blockedApprove = await SendMutationAsync(dentist, HttpMethod.Post, $"/api/v1/prescriptions/{prescription.Id}/approve", new ApprovePrescriptionRequest(prescription.Version, prescription.ContentHash), NewKey());
        Assert.Equal((HttpStatusCode)422, blockedApprove.StatusCode);
        var blockedBody = await blockedApprove.Content.ReadAsStringAsync();
        Assert.Contains("line[1].route", blockedBody, StringComparison.Ordinal);
        Assert.Contains("P04_REQUIRED_ROUTE", blockedBody, StringComparison.Ordinal);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<DentalPracticeDbContext>();
            Assert.Null(await db.ClinicianMedicationLines.AsNoTracking().Where(x => x.PrescriptionDraftId == prescription.Id).Select(x => x.Route).SingleAsync());
        }

        var completedLine = incompleteLine with { Route = "Synthetic academic route" };
        using var edit = await SendMutationAsync(dentist, HttpMethod.Put, $"/api/v1/prescriptions/{prescription.Id}/draft", new UpdatePrescriptionDraftRequest(prescription.Version, "Manual synthetic note", [completedLine]), NewKey());
        Assert.Equal(HttpStatusCode.OK, edit.StatusCode);
        encounter = (await edit.Content.ReadFromJsonAsync<EncounterDto>(WebJson))!;
        prescription = Assert.Single(encounter.Prescriptions);
        using var review = await SendMutationAsync(dentist, HttpMethod.Post, $"/api/v1/prescriptions/{prescription.Id}/review", new ReviewPrescriptionRequest(prescription.Version), NewKey());
        Assert.Equal(HttpStatusCode.OK, review.StatusCode);
        encounter = (await review.Content.ReadFromJsonAsync<EncounterDto>(WebJson))!;
        prescription = Assert.Single(encounter.Prescriptions);
        using var approve = await SendMutationAsync(dentist, HttpMethod.Post, $"/api/v1/prescriptions/{prescription.Id}/approve", new ApprovePrescriptionRequest(prescription.Version, prescription.ContentHash), NewKey());
        Assert.Equal(HttpStatusCode.OK, approve.StatusCode);
        Assert.Single((await approve.Content.ReadFromJsonAsync<EncounterDto>(WebJson))!.ApprovalSnapshots);
    }

    [Fact]
    public async Task P04_I01_StaleReviewHashAndParallelApprovals_CommitExactlyOneSnapshot()
    {
        using var dentist = await LoginClientAsync(SyntheticFixtures.ClinicADentistLogin);
        var (registrationId, _) = await SeededRegistrationScopeAsync();
        var encounter = await CreateEncounterAsync(dentist, registrationId, NewKey());
        var revision = encounter.Revisions.Single();
        var prescription = await CreatePrescriptionAsync(dentist, encounter, revision, CompleteLine());
        using var initialReview = await SendMutationAsync(dentist, HttpMethod.Post, $"/api/v1/prescriptions/{prescription.Id}/review", new ReviewPrescriptionRequest(prescription.Version), NewKey());
        Assert.Equal(HttpStatusCode.OK, initialReview.StatusCode);
        encounter = (await initialReview.Content.ReadFromJsonAsync<EncounterDto>(WebJson))!;
        prescription = Assert.Single(encounter.Prescriptions);
        var staleHash = prescription.ContentHash;

        var editedLine = CompleteLine() with { Dose = "Synthetic changed dose" };
        using var edit = await SendMutationAsync(dentist, HttpMethod.Put, $"/api/v1/prescriptions/{prescription.Id}/draft", new UpdatePrescriptionDraftRequest(prescription.Version, "Edited manual note", [editedLine]), NewKey());
        Assert.Equal(HttpStatusCode.OK, edit.StatusCode);
        encounter = (await edit.Content.ReadFromJsonAsync<EncounterDto>(WebJson))!;
        prescription = Assert.Single(encounter.Prescriptions);
        using var reviewAfterEdit = await SendMutationAsync(dentist, HttpMethod.Post, $"/api/v1/prescriptions/{prescription.Id}/review", new ReviewPrescriptionRequest(prescription.Version), NewKey());
        Assert.Equal(HttpStatusCode.OK, reviewAfterEdit.StatusCode);
        encounter = (await reviewAfterEdit.Content.ReadFromJsonAsync<EncounterDto>(WebJson))!;
        prescription = Assert.Single(encounter.Prescriptions);
        using var staleApprove = await SendMutationAsync(dentist, HttpMethod.Post, $"/api/v1/prescriptions/{prescription.Id}/approve", new ApprovePrescriptionRequest(prescription.Version, staleHash), NewKey());
        Assert.Equal(HttpStatusCode.Conflict, staleApprove.StatusCode);

        var approveRequest = new ApprovePrescriptionRequest(prescription.Version, prescription.ContentHash);
        var outcomes = await Task.WhenAll(
            SendMutationAsync(dentist, HttpMethod.Post, $"/api/v1/prescriptions/{prescription.Id}/approve", approveRequest, NewKey()),
            SendMutationAsync(dentist, HttpMethod.Post, $"/api/v1/prescriptions/{prescription.Id}/approve", approveRequest, NewKey()));
        try
        {
            Assert.Single(outcomes, x => x.StatusCode == HttpStatusCode.OK);
            Assert.Single(outcomes, x => x.StatusCode == HttpStatusCode.Conflict);
        }
        finally
        {
            foreach (var outcome in outcomes) outcome.Dispose();
        }

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<DentalPracticeDbContext>();
        Assert.Equal(1, await db.ApprovalSnapshots.CountAsync(x => x.RevisionId == prescription.RevisionId && x.PrescriptionDraftId == prescription.Id));
    }

    [Fact]
    public async Task P04_U01_AmendmentCreatesNewApprovedVersionAndPreservesOriginalSnapshotAndRevision()
    {
        using var dentist = await LoginClientAsync(SyntheticFixtures.ClinicADentistLogin);
        var (registrationId, _) = await SeededRegistrationScopeAsync();
        var encounter = await CreateEncounterAsync(dentist, registrationId, NewKey());
        var originalRevision = encounter.Revisions.Single();
        var originalPrescription = await CreatePrescriptionAsync(dentist, encounter, originalRevision, CompleteLine());
        encounter = await ReviewAndApproveAsync(dentist, encounter.Id, originalPrescription, NewKey());
        originalPrescription = encounter.Prescriptions.Single();
        var originalSnapshot = Assert.Single(encounter.ApprovalSnapshots);
        var originalContent = originalRevision.Findings;

        var amendment = new AmendPrescriptionRequest(
            originalPrescription.Version,
            "Synthetic correction reason",
            "Amended synthetic findings",
            "Amended synthetic instructions",
            [CompleteLine("SYN-ACADEMIC-002", "Synthetic academic label amended")]);
        using var amended = await SendMutationAsync(dentist, HttpMethod.Post, $"/api/v1/prescriptions/{originalPrescription.Id}/amend", amendment, NewKey());
        Assert.Equal(HttpStatusCode.Created, amended.StatusCode);
        encounter = (await amended.Content.ReadFromJsonAsync<EncounterDto>(WebJson))!;
        Assert.Equal(2, encounter.Revisions.Count);
        Assert.Equal(originalContent, encounter.Revisions.Single(x => x.Id == originalRevision.Id).Findings);
        Assert.Contains(encounter.ApprovalSnapshots, x => x.Id == originalSnapshot.Id && x.ReviewedHash == originalSnapshot.ReviewedHash);
        var amendedPrescription = encounter.Prescriptions.Single(x => x.Id != originalPrescription.Id);
        var amendmentLink = Assert.Single(encounter.AmendmentLinks);
        Assert.Equal(originalRevision.Id, amendmentLink.OriginalRevisionId);
        Assert.Equal(amendedPrescription.RevisionId, amendmentLink.NewRevisionId);
        Assert.Equal(originalSnapshot.Id, amendmentLink.OriginalApprovalSnapshotId);
        using (var alternateDraft = await SendMutationAsync(
            dentist,
            HttpMethod.Post,
            "/api/v1/prescriptions",
            new CreatePrescriptionRequest(encounter.Id, originalRevision.Id, "Alternate draft", [CompleteLine()]),
            NewKey()))
            Assert.Equal(HttpStatusCode.Conflict, alternateDraft.StatusCode);

        using (var patient = await LoginClientAsync(SyntheticFixtures.PatientClinicALogin))
        using (var patientRead = await patient.GetAsync($"/api/v1/encounters/{encounter.Id}"))
        {
            Assert.Equal(HttpStatusCode.OK, patientRead.StatusCode);
            var patientPayload = (await patientRead.Content.ReadFromJsonAsync<EncounterDto>(WebJson))!;
            Assert.All(patientPayload.Prescriptions, x => Assert.Equal(nameof(EncounterWorkflowStatus.Approved), x.Status));
            Assert.All(patientPayload.Revisions, x => Assert.Equal(nameof(EncounterWorkflowStatus.Approved), x.Status));
            Assert.Single(patientPayload.Prescriptions);
            Assert.Single(patientPayload.Revisions);
        }

        encounter = await ReviewAndApproveAsync(dentist, encounter.Id, amendedPrescription, NewKey());
        Assert.Equal(2, encounter.ApprovalSnapshots.Count);
        Assert.Equal(2, encounter.Prescriptions.Count(x => x.Status == nameof(EncounterWorkflowStatus.Approved)));
    }

    [Fact]
    public async Task P06_P04_GAP_002_Items4And6_HistoricalSnapshotReproductionExcludesV2MutableDraft()
    {
        using var dentist = await LoginClientAsync(SyntheticFixtures.ClinicADentistLogin);
        var (registrationId, _) = await SeededRegistrationScopeAsync();

        const string v1Findings = "V1 immutable findings: synthetic Malayalam baseline.";
        const string v1Instructions = "V1 immutable patient instructions: synthetic baseline only.";
        const string v1Medication = "SYNTH-MED-V1";

        var encounter = await CreateEncounterAsync(
            dentist,
            registrationId,
            NewKey(),
            v1Findings,
            v1Instructions);
        var v1Revision = encounter.Revisions.Single();
        var v1Prescription = await CreatePrescriptionAsync(
            dentist,
            encounter,
            v1Revision,
            CompleteLine(v1Medication, "Synthetic V1 medication placeholder"));
        encounter = await ReviewAndApproveAsync(dentist, encounter.Id, v1Prescription, NewKey());
        v1Prescription = encounter.Prescriptions.Single(x => x.Id == v1Prescription.Id);
        var v1Snapshot = Assert.Single(encounter.ApprovalSnapshots);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<DentalPracticeDbContext>();
            var storedV1 = await db.ApprovalSnapshots.AsNoTracking().SingleAsync(x => x.Id == v1Snapshot.Id);
            Assert.NotNull(storedV1.ContentSnapshotJson);
            Assert.NotNull(storedV1.ContentDigest);
            Assert.Equal(
                Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(storedV1.ContentSnapshotJson!))),
                storedV1.ContentDigest);
            Assert.Contains(v1Findings, storedV1.ContentSnapshotJson, StringComparison.Ordinal);
            Assert.Contains(v1Instructions, storedV1.ContentSnapshotJson, StringComparison.Ordinal);
            Assert.Contains(v1Medication, storedV1.ContentSnapshotJson, StringComparison.Ordinal);

            var v1Asset = await db.DocumentAssets.AsNoTracking()
                .SingleAsync(x => x.ApprovalSnapshotId == v1Snapshot.Id && x.Locale == "en-ml");

            var ready = false;
            byte[]? originalV1Pdf = null;
            for (var attempt = 0; attempt < 40; attempt++)
            {
                using var statusResponse = await dentist.GetAsync($"/api/v1/documents/{v1Asset.Id}/status");
                Assert.Equal(HttpStatusCode.OK, statusResponse.StatusCode);
                var status = await statusResponse.Content.ReadFromJsonAsync<DocumentStatusDto>(WebJson);
                if (status?.Status == nameof(DocumentAssetStatus.Ready))
                {
                    using var download = await dentist.GetAsync($"/api/v1/documents/{v1Asset.Id}/download");
                    originalV1Pdf = await download.Content.ReadAsByteArrayAsync();
                    Assert.True(originalV1Pdf.AsSpan().StartsWith("%PDF-"u8));
                    ready = true;
                    break;
                }
                await Task.Delay(TimeSpan.FromMilliseconds(250));
            }
            Assert.True(ready);
            Assert.NotNull(originalV1Pdf);

            const string v2Findings = "V2 mutable findings: completely distinct synthetic amendment text.";
            const string v2Instructions = "V2 mutable instructions: completely distinct synthetic amendment text.";
            const string v2Medication = "SYNTH-MED-V2";
            using var amended = await SendMutationAsync(
                dentist,
                HttpMethod.Post,
                $"/api/v1/prescriptions/{v1Prescription.Id}/amend",
                new AmendPrescriptionRequest(
                    v1Prescription.Version,
                    "Synthetic P06 amendment for reproducibility verification",
                    v2Findings,
                    v2Instructions,
                    [CompleteLine(v2Medication, "Synthetic V2 medication placeholder")]),
                NewKey());
            Assert.Equal(HttpStatusCode.Created, amended.StatusCode);

            var amendedEncounter = (await amended.Content.ReadFromJsonAsync<EncounterDto>(WebJson))!;
            var v2Prescription = amendedEncounter.Prescriptions.Single(x => x.Id != v1Prescription.Id);

            var v2Revision = await db.EncounterRevisions.AsNoTracking()
                .SingleAsync(x => x.Id == v2Prescription.RevisionId);
            Assert.Equal(2, v2Revision.RevisionNumber);
            Assert.Equal(v1Revision.Id, v2Revision.SupersedesRevisionId);

            var v2DraftRow = await db.PrescriptionDrafts.AsNoTracking()
                .SingleAsync(x => x.Id == v2Prescription.Id);
            var v2MutableRevision = await db.EncounterRevisions.AsNoTracking()
                .SingleAsync(x => x.Id == v2DraftRow.RevisionId);
            Assert.Equal(v2Findings, v2MutableRevision.Findings);
            Assert.Equal(v2Instructions, v2MutableRevision.PatientInstructions);
            Assert.Contains(
                v2Medication,
                await db.ClinicianMedicationLines.AsNoTracking()
                    .Where(x => x.PrescriptionDraftId == v2Prescription.Id)
                    .Select(x => x.SyntheticMedicationCode)
                    .ToListAsync());

            encounter = await ReviewAndApproveAsync(dentist, amendedEncounter.Id, v2Prescription, NewKey());
            Assert.Equal(2, encounter.ApprovalSnapshots.Count);
            var v2Snapshot = encounter.ApprovalSnapshots.Single(x => x.Id != v1Snapshot.Id);
            var storedV2 = await db.ApprovalSnapshots.AsNoTracking().SingleAsync(x => x.Id == v2Snapshot.Id);
            Assert.Contains(v2Findings, storedV2.ContentSnapshotJson, StringComparison.Ordinal);

            using var snapshotDocument = JsonDocument.Parse(storedV1.ContentSnapshotJson!);
            Assert.Equal(v1Snapshot.Id, storedV1.Id);
            Assert.Equal(1, snapshotDocument.RootElement.GetProperty("revisionNumber").GetInt32());
            Assert.Equal(v1Snapshot.AuthorizedDentistId, Guid.Parse(snapshotDocument.RootElement.GetProperty("authorizedDentistId").GetString()!));
            Assert.Contains(v1Findings, snapshotDocument.RootElement.GetProperty("findings").GetString(), StringComparison.Ordinal);
            Assert.DoesNotContain(v2Findings, storedV1.ContentSnapshotJson, StringComparison.Ordinal);

            var v1Encounter = await db.Encounters.AsNoTracking()
                .SingleAsync(x => x.Id == v1Snapshot.EncounterId);
            var renderer = new QuestPdfRenderer();
            var reproduced = await renderer.RenderAsync(
                new PdfRenderRequest(
                    storedV1.ContentSnapshotJson!,
                    "en-ml",
                    "p05-v1",
                    storedV1.Id,
                    storedV1.ApprovedAtUtc,
                    v1Encounter.CreatedAtUtc),
                CancellationToken.None);
            Assert.True(reproduced.Content.AsSpan().StartsWith("%PDF-"u8));
            Assert.Equal(64, Convert.ToHexStringLower(SHA256.HashData(reproduced.Content)).Length);
            Assert.Equal(64, Convert.ToHexStringLower(SHA256.HashData(originalV1Pdf)).Length);

            var reproducedTextSource = Encoding.UTF8.GetString(reproduced.Content);
            Assert.DoesNotContain(v2Findings, reproducedTextSource, StringComparison.Ordinal);
            Assert.DoesNotContain(v2Instructions, reproducedTextSource, StringComparison.Ordinal);
            Assert.DoesNotContain(v2Medication, reproducedTextSource, StringComparison.Ordinal);

            Assert.True(await db.AmendmentLinks.AsNoTracking()
                .AnyAsync(x =>
                    x.OriginalApprovalSnapshotId == v1Snapshot.Id
                    && x.NewRevisionId == v2Revision.Id));
        }
    }

    [Fact]
    public async Task P04_GAP_002_P05_F01_P05_F02_P05_S01_ApprovedSnapshotRendersAndDownloadsForScopedAccess()
    {
        Assert.Contains(factory.Services.GetServices<IHostedService>(), service => service is DocumentRenderWorker);
        using var dentist = await LoginClientAsync(SyntheticFixtures.ClinicADentistLogin);
        var (registrationId, _) = await SeededRegistrationScopeAsync();
        var glyphSamples = "കൂട്ടക്ഷരങ്ങൾ; സ്ത്രം, ക്ഷ, ന്ത, ക്ക, ള്ള; ചിഹ്നങ്ങൾ: കി, കീ, കു, കൂ, കെ, കേ, കൈ, കൊ, കോ; ചില്ലുകൾ: ൺ, ൻ, ർ, ൽ, ൾ; English + മലയാളം; numerals 1234567890.";
        var longWrappingText = string.Join(" ", Enumerable.Repeat(
            $"Synthetic long wrapping sample with English and Malayalam {glyphSamples}",
            12));
        var encounter = await CreateEncounterAsync(
            dentist,
            registrationId,
            NewKey(),
            $"Synthetic findings for layout verification: {glyphSamples} {longWrappingText}",
            $"Synthetic instructions for wrapping only: {longWrappingText}");
        var revision = encounter.Revisions.Single();
        var prescription = await CreatePrescriptionAsync(
            dentist,
            encounter,
            revision,
            CompleteLine(
                name: $"Synthetic placeholder | മലയാളം {glyphSamples}",
                instructions: $"Synthetic-only line | English + മലയാളം {glyphSamples}"));
        encounter = await ReviewAndApproveAsync(dentist, encounter.Id, prescription, NewKey());
        prescription = encounter.Prescriptions.Single();
        var snapshot = Assert.Single(encounter.ApprovalSnapshots);
        var auditStart = DateTimeOffset.UtcNow;

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<DentalPracticeDbContext>();
        var storedSnapshot = await db.ApprovalSnapshots.AsNoTracking().SingleAsync(x => x.Id == snapshot.Id);
        Assert.Equal(1, storedSnapshot.HashSchemeVersion);
        Assert.NotNull(storedSnapshot.ContentSnapshotJson);
        Assert.Contains("കൂട്ട", storedSnapshot.ContentSnapshotJson, StringComparison.Ordinal);
        Assert.DoesNotContain("???", storedSnapshot.ContentSnapshotJson, StringComparison.Ordinal);
        using var snapshotContent = JsonDocument.Parse(storedSnapshot.ContentSnapshotJson);
        Assert.Contains(
            glyphSamples,
            snapshotContent.RootElement.GetProperty("findings").GetString(),
            StringComparison.Ordinal);
        Assert.Equal(
            Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(storedSnapshot.ContentSnapshotJson!))),
            storedSnapshot.ContentDigest);
        using (var blockedEdit = await SendMutationAsync(
            dentist,
            HttpMethod.Put,
            $"/api/v1/prescriptions/{prescription.Id}/draft",
            new UpdatePrescriptionDraftRequest(
                prescription.Version,
                "Synthetic attempted post-approval edit",
                [CompleteLine(name: "Synthetic attempted edit")]),
            NewKey()))
            Assert.Equal(HttpStatusCode.Conflict, blockedEdit.StatusCode);

        var asset = await db.DocumentAssets.AsNoTracking().SingleAsync(x => x.ApprovalSnapshotId == snapshot.Id);
        Assert.Contains(asset.Status, new[]
        {
            DocumentAssetStatus.Queued,
            DocumentAssetStatus.Processing,
            DocumentAssetStatus.Ready
        });
        Assert.Single(await db.DocumentRenderJobs.AsNoTracking().Where(x => x.DocumentAssetId == asset.Id).ToListAsync());

        using var render = await dentist.PostAsJsonAsync(
            $"/api/v1/approved-prescriptions/{prescription.Id}/render",
            new RenderApprovedPrescriptionRequest());
        Assert.True(render.StatusCode is HttpStatusCode.Accepted or HttpStatusCode.OK,
            $"Render request returned {(int)render.StatusCode}: {await render.Content.ReadAsStringAsync()}");

        DocumentStatusDto? status = null;
        for (var attempt = 0; attempt < 40; attempt++)
        {
            using var statusResponse = await dentist.GetAsync($"/api/v1/documents/{asset.Id}/status");
            Assert.Equal(HttpStatusCode.OK, statusResponse.StatusCode);
            status = await statusResponse.Content.ReadFromJsonAsync<DocumentStatusDto>(WebJson);
            if (status?.Status == nameof(DocumentAssetStatus.Ready))
                break;
            await Task.Delay(TimeSpan.FromMilliseconds(250));
        }

        Assert.NotNull(status);
        var jobInfo = await db.DocumentRenderJobs.AsNoTracking()
            .Where(x => x.DocumentAssetId == asset.Id)
            .Select(x => new { x.Status, x.AttemptCount, x.LastErrorCode })
            .SingleAsync();
        Assert.True(status.Status == nameof(DocumentAssetStatus.Ready),
            $"Expected a ready PDF, got asset={status.Status}, job={jobInfo.Status}, attempts={jobInfo.AttemptCount}, error={jobInfo.LastErrorCode}.");
        Assert.NotNull(status.Digest);
        using (var statusResponse = await dentist.GetAsync($"/api/v1/documents/{asset.Id}/status"))
        {
            var statusJson = await statusResponse.Content.ReadAsStringAsync();
            Assert.DoesNotContain("PrivateKey", statusJson, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Findings", statusJson, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(glyphSamples, statusJson, StringComparison.Ordinal);
        }

        using var download = await dentist.GetAsync($"/api/v1/documents/{asset.Id}/download");
        var bilingualPdf = await AssertSecurePdfDownloadAsync(download, status.Digest);

        using var patient = await LoginClientAsync(SyntheticFixtures.PatientClinicALogin);
        using var patientList = await patient.GetAsync("/api/v1/patient/documents");
        Assert.Equal(HttpStatusCode.OK, patientList.StatusCode);
        var patientDocuments = await patientList.Content.ReadFromJsonAsync<List<PatientDocumentDto>>(WebJson);
        Assert.Contains(patientDocuments!, x => x.Id == asset.Id);
        Assert.All(patientDocuments!, item => Assert.Equal(nameof(DocumentAssetStatus.Ready), item.Status));

        using var englishRender = await dentist.PostAsJsonAsync(
            $"/api/v1/approved-prescriptions/{prescription.Id}/render",
            new RenderApprovedPrescriptionRequest("en"),
            WebJson);
        Assert.True(englishRender.StatusCode is HttpStatusCode.Accepted or HttpStatusCode.OK,
            $"English render request returned {(int)englishRender.StatusCode}: {await englishRender.Content.ReadAsStringAsync()}");
        var englishQueuedStatus = await englishRender.Content.ReadFromJsonAsync<DocumentStatusDto>(WebJson);
        Assert.NotNull(englishQueuedStatus);

        DocumentStatusDto? englishStatus = null;
        for (var attempt = 0; attempt < 40; attempt++)
        {
            using var englishStatusResponse = await dentist.GetAsync($"/api/v1/documents/{englishQueuedStatus.Id}/status");
            Assert.Equal(HttpStatusCode.OK, englishStatusResponse.StatusCode);
            englishStatus = await englishStatusResponse.Content.ReadFromJsonAsync<DocumentStatusDto>(WebJson);
            if (englishStatus?.Status == nameof(DocumentAssetStatus.Ready))
                break;
            await Task.Delay(TimeSpan.FromMilliseconds(250));
        }

        Assert.NotNull(englishStatus);
        Assert.Equal("en", englishStatus.Locale);
        Assert.Equal(nameof(DocumentAssetStatus.Ready), englishStatus.Status);
        using var englishDownload = await dentist.GetAsync($"/api/v1/documents/{englishStatus.Id}/download");
        var englishPdf = await AssertSecurePdfDownloadAsync(englishDownload, englishStatus.Digest);
        Assert.NotEqual(Convert.ToHexStringLower(SHA256.HashData(bilingualPdf)), Convert.ToHexStringLower(SHA256.HashData(englishPdf)));

        using (var patientDocumentsResponse = await patient.GetAsync("/api/v1/patient/documents"))
        {
            var owningPatientDocuments = await patientDocumentsResponse.Content.ReadFromJsonAsync<List<PatientDocumentDto>>(WebJson);
            Assert.Contains(owningPatientDocuments!, item => item.Id == asset.Id && item.Locale == "en-ml");
            Assert.Contains(owningPatientDocuments!, item => item.Id == englishStatus.Id && item.Locale == "en");
        }

        using var otherPatient = await LoginClientAsync(SyntheticFixtures.PatientClinicBLogin);
        using (var otherPatientList = await otherPatient.GetAsync("/api/v1/patient/documents"))
        {
            Assert.Equal(HttpStatusCode.OK, otherPatientList.StatusCode);
            var otherDocuments = await otherPatientList.Content.ReadFromJsonAsync<List<PatientDocumentDto>>(WebJson);
            Assert.DoesNotContain(otherDocuments!, item => item.Id == asset.Id || item.Id == englishStatus.Id);
        }

        using var receptionist = await LoginClientAsync(SyntheticFixtures.ClinicAReceptionistLogin);
        using var deniedDownload = await receptionist.GetAsync($"/api/v1/documents/{asset.Id}/download");
        Assert.Equal(HttpStatusCode.NotFound, deniedDownload.StatusCode);
        var deniedBody = await deniedDownload.Content.ReadAsStringAsync();
        Assert.DoesNotContain(glyphSamples, deniedBody, StringComparison.Ordinal);
        Assert.DoesNotContain(storedSnapshot.ContentSnapshotJson!, deniedBody, StringComparison.Ordinal);

        var guessedId = Guid.NewGuid();
        using var guessedStatus = await dentist.GetAsync($"/api/v1/documents/{guessedId}/status");
        Assert.Equal(HttpStatusCode.NotFound, guessedStatus.StatusCode);
        var guessedBody = await guessedStatus.Content.ReadAsStringAsync();
        Assert.DoesNotContain(glyphSamples, guessedBody, StringComparison.Ordinal);
        Assert.DoesNotContain(storedSnapshot.ContentSnapshotJson!, guessedBody, StringComparison.Ordinal);

        var allowedAndDeniedAudits = await db.AccessAudits.AsNoTracking()
            .Where(x => x.OccurredAtUtc >= auditStart
                && (x.DocumentAssetId == asset.Id || x.DocumentAssetId == englishStatus.Id || x.DocumentAssetId == guessedId))
            .ToListAsync();
        Assert.Contains(allowedAndDeniedAudits, row => row.Outcome == "Allowed");
        Assert.Contains(allowedAndDeniedAudits, row => row.Outcome == "Denied");
        var auditText = string.Join("|", allowedAndDeniedAudits.SelectMany(row => new[]
        {
            row.ActorKey, row.ActorRole, row.Action, row.Outcome, row.CorrelationId
        }));
        Assert.DoesNotContain(glyphSamples, auditText, StringComparison.Ordinal);
        Assert.DoesNotContain("PrivateKey", auditText, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(storedSnapshot.ContentSnapshotJson!, auditText, StringComparison.Ordinal);
    }

    private async Task<EncounterDto> CreateEncounterAsync(
        HttpClient dentist,
        Guid patientRegistrationId,
        string key,
        string findings = "Synthetic academic findings",
        string instructions = "Synthetic academic instructions")
    {
        using var response = await SendMutationAsync(dentist, HttpMethod.Post, "/api/v1/encounters",
            new CreateEncounterRequest(1, patientRegistrationId, findings, instructions), key);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<EncounterDto>(WebJson))!;
    }

    private async Task<PrescriptionDraftDto> CreatePrescriptionAsync(HttpClient dentist, EncounterDto encounter, EncounterRevisionDto revision, MedicationLineRequest line)
    {
        using var response = await SendMutationAsync(dentist, HttpMethod.Post, "/api/v1/prescriptions",
            new CreatePrescriptionRequest(encounter.Id, revision.Id, "Synthetic academic clinician note", [line]), NewKey());
        Assert.True(response.StatusCode == HttpStatusCode.Created,
            $"Prescription creation returned {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
        return (await response.Content.ReadFromJsonAsync<EncounterDto>(WebJson))!.Prescriptions.Single();
    }

    private async Task<EncounterDto> ReviewAndApproveAsync(HttpClient dentist, Guid encounterId, PrescriptionDraftDto prescription, string reviewKey)
    {
        using var review = await SendMutationAsync(dentist, HttpMethod.Post, $"/api/v1/prescriptions/{prescription.Id}/review",
            new ReviewPrescriptionRequest(prescription.Version), reviewKey);
        Assert.Equal(HttpStatusCode.OK, review.StatusCode);
        var encounter = (await review.Content.ReadFromJsonAsync<EncounterDto>(WebJson))!;
        prescription = encounter.Prescriptions.Single(x => x.Id == prescription.Id);
        using var approve = await SendMutationAsync(dentist, HttpMethod.Post, $"/api/v1/prescriptions/{prescription.Id}/approve",
            new ApprovePrescriptionRequest(prescription.Version, prescription.ContentHash), NewKey());
        Assert.Equal(HttpStatusCode.OK, approve.StatusCode);
        return (await approve.Content.ReadFromJsonAsync<EncounterDto>(WebJson))!;
    }

    private async Task<(Guid RegistrationId, Guid CareGrantId)> SeededRegistrationScopeAsync()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<DentalPracticeDbContext>();
        var registration = await db.PatientRegistrations.AsNoTracking().SingleAsync(x => x.ChartRef == "CHART-A-0001");
        var profile = await db.DentistProfiles.AsNoTracking().SingleAsync(x => x.ClinicId == 1 && x.Principal!.NormalizedUserName == SyntheticFixtures.ClinicADentistLogin.ToUpperInvariant());
        var grant = await db.ClinicPatientCareGrants.AsNoTracking().SingleAsync(x => x.ClinicId == 1 && x.PatientRegistrationId == registration.Id && x.DentistProfileId == profile.Id && x.Status == CareGrantStatus.Active && x.RevokedAtUtc == null);
        return (registration.Id, grant.Id);
    }

    private async Task<int[]> WorkflowCountsAsync()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<DentalPracticeDbContext>();
        return
        [
            await db.Encounters.CountAsync(),
            await db.EncounterRevisions.CountAsync(),
            await db.PrescriptionDrafts.CountAsync(),
            await db.ClinicianMedicationLines.CountAsync(),
            await db.PrescriptionValidationFlags.CountAsync(),
            await db.ApprovalSnapshots.CountAsync(),
            await db.AmendmentLinks.CountAsync(),
            await db.AuditEvents.CountAsync()
        ];
    }

    private async Task SetCareGrantRevokedAsync(Guid grantId, bool revoked)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<DentalPracticeDbContext>();
        var grant = await db.ClinicPatientCareGrants.SingleAsync(x => x.Id == grantId);
        grant.Status = revoked ? CareGrantStatus.Revoked : CareGrantStatus.Active;
        grant.RevokedAtUtc = revoked ? DateTimeOffset.UtcNow : null;
        grant.Version++;
        await db.SaveChangesAsync();
    }

    private async Task<HttpClient> LoginClientAsync(string login)
    {
        var client = factory.CreateClient();
        using var response = await client.PostAsJsonAsync("/api/v1/auth/login", new { login, password = SyntheticFixtures.DemoPassword });
        response.EnsureSuccessStatusCode();
        var session = await response.Content.ReadFromJsonAsync<LoginResponse>(WebJson);
        Assert.NotNull(session);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);
        return client;
    }

    private static async Task<HttpResponseMessage> SendMutationAsync(HttpClient client, HttpMethod method, string path, object payload, string key)
    {
        using var request = new HttpRequestMessage(method, path) { Content = JsonContent.Create(payload, options: WebJson) };
        request.Headers.Add("Idempotency-Key", key);
        return await client.SendAsync(request);
    }

    private static MedicationLineRequest CompleteLine(
        string code = "SYN-ACADEMIC-001",
        string name = "Synthetic academic placeholder",
        string dose = "Synthetic academic dose",
        string instructions = "No real drug or protocol")
        => new(1, code, name, dose, "Synthetic academic frequency", "Synthetic academic duration", "Synthetic academic route", instructions);

    private static async Task<byte[]> AssertSecurePdfDownloadAsync(HttpResponseMessage response, string? expectedDigest)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/pdf", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains("no-store", response.Headers.CacheControl?.ToString() ?? "", StringComparison.OrdinalIgnoreCase);
        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("attachment", response.Content.Headers.ContentDisposition?.DispositionType);
        var pdf = await response.Content.ReadAsByteArrayAsync();
        Assert.True(pdf.AsSpan().StartsWith("%PDF-"u8));
        Assert.Equal(pdf.LongLength, response.Content.Headers.ContentLength ?? -1);
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(pdf)), expectedDigest);
        return pdf;
    }

    private static string NewKey() => $"p04-{Guid.NewGuid():N}";
}
