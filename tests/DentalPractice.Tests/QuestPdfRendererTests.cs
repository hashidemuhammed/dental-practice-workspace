using System.Text.Json;
using DentalPractice.Application;
using DentalPractice.Infrastructure;

namespace DentalPractice.Tests;

public sealed class QuestPdfRendererTests
{
    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task P05_RendererProducesAValidBilingualSyntheticPdf()
    {
        var renderer = new QuestPdfRenderer();
        var content = JsonSerializer.Serialize(new
        {
            schemaVersion = 1,
            clinicId = 1,
            encounterId = Guid.NewGuid(),
            patientRegistrationId = Guid.NewGuid(),
            revisionId = Guid.NewGuid(),
            revisionNumber = 1,
            prescriptionDraftId = Guid.NewGuid(),
            authorizedDentistId = Guid.NewGuid(),
            findings = "Synthetic Malayalam test: മലയാളം conjunct പരീക്ഷണം",
            patientInstructions = "Synthetic instructions only",
            clinicianNotes = "Synthetic notes",
            lines = new[]
            {
                new
                {
                    lineOrder = 1,
                    syntheticMedicationCode = "SYN-ACADEMIC-001",
                    syntheticMedicationName = "Synthetic placeholder",
                    dose = "Synthetic dose",
                    frequency = "Synthetic frequency",
                    duration = "Synthetic duration",
                    route = "Synthetic route",
                    instructions = "No real treatment information"
                }
            }
        }, WebJson);

        var rendered = await renderer.RenderAsync(new PdfRenderRequest(content, "en-ml", "p05-v1"), CancellationToken.None);
        Assert.True(rendered.Content.AsSpan().StartsWith("%PDF-"u8));
    }
}
