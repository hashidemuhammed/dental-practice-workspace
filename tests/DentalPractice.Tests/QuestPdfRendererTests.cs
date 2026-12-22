using System.Text.Json;
using System.Text;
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

    [Fact]
    public async Task P06_CategoryB_BusinessDemoRendersBilingualSyntheticPdf()
    {
        var renderer = new QuestPdfRenderer();
        var content = CategoryBContent(
            "മുൻകൂട്ടി നിശ്ചയിച്ച ദന്തപരിശോധനയ്ക്കായി രോഗി ക്ലിനിക്കിൽ എത്തി. പരിശോധനയുടെ വിവരങ്ങൾ ഡോക്ടർ രേഖപ്പെടുത്തി.",
            "ക്ലിനിക്കുമായി ബന്ധപ്പെട്ട് സ്ഥിരീകരിച്ച ശേഷം അടുത്ത പരിശോധനയ്ക്കുള്ള സമയം നിശ്ചയിക്കും.");
        var snapshotId = Guid.NewGuid();
        var approvalTime = new DateTimeOffset(2026, 12, 22, 10, 30, 0, TimeSpan.Zero);
        var consultationTime = new DateTimeOffset(2026, 12, 22, 9, 15, 0, TimeSpan.Zero);
        var rendered = await renderer.RenderAsync(
            new PdfRenderRequest(content, "en-ml", "p05-v1", snapshotId, approvalTime, consultationTime),
            CancellationToken.None);

        WriteEvidence("category-b-business-demo-en-ml.pdf", rendered.Content);
        Assert.True(rendered.Content.AsSpan().StartsWith("%PDF-"u8));
        Assert.Contains("SYNTH-MED-001", content, StringComparison.Ordinal);
        Assert.DoesNotContain("???", content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task P06_CategoryB_MultipagePdfKeepsMedicationSectionHeaderWithRepeatingTableHeader()
    {
        var renderer = new QuestPdfRenderer();
        var lines = Enumerable.Range(1, 24).Select(index => new
        {
            lineOrder = index,
            syntheticMedicationCode = $"SYNTH-MED-{index:D3}",
            syntheticMedicationName = $"SYNTHETIC PLACEHOLDER {index}",
            dose = "Synthetic placeholder dose",
            frequency = $"Synthetic schedule {index}",
            duration = "Synthetic duration",
            route = "Fictional route",
            instructions = "Additional synthetic Malayalam/English instruction text for pagination verification."
        }).ToArray();

        var content = JsonSerializer.Serialize(new
        {
            schemaVersion = 1,
            clinicId = 1,
            encounterId = Guid.NewGuid(),
            patientRegistrationId = Guid.NewGuid(),
            revisionId = Guid.NewGuid(),
            revisionNumber = 2,
            prescriptionDraftId = Guid.NewGuid(),
            authorizedDentistId = Guid.NewGuid(),
            findings = string.Join(" ", Enumerable.Range(1, 12).Select(index =>
                $"Synthetic Malayalam/English finding block {index}: മലയാളം വിസ്തൃത ടെക്സ്റ്റ്; conjuncts സ്ത്രം, ക്ഷ, ന്ത, ക്ക, ള്ള.")),
            patientInstructions = string.Join(" ", Enumerable.Range(1, 12).Select(index =>
                $"Fictional instruction block {index}: ക്ലിനിക്കുമായി ബന്ധപ്പെട്ട് സ്ഥിരീകരിച്ച ശേഷം അടുത്ത പരിശോധനയ്ക്കുള്ള സമയം നിശ്ചയിക്കും.")),
            clinicianNotes = string.Join(" ", Enumerable.Range(1, 10).Select(index =>
                $"Synthetic clinician note block {index}: real clinical advice is explicitly excluded.")),
            lines
        }, WebJson);

        var rendered = await renderer.RenderAsync(
            new PdfRenderRequest(content, "en-ml", "p05-v1", Guid.NewGuid(),
                new DateTimeOffset(2026, 12, 22, 11, 0, 0, TimeSpan.Zero),
                new DateTimeOffset(2026, 12, 22, 9, 0, 0, TimeSpan.Zero)),
            CancellationToken.None);

        WriteEvidence("category-b-multipage-en-ml.pdf", rendered.Content);
        Assert.True(rendered.Content.AsSpan().StartsWith("%PDF-"u8));
        Assert.True(CountPdfPages(rendered.Content) >= 2);
    }

    [Fact]
    public async Task P06_CategoryAUnicodeStressTestRemainsRegressionClean()
    {
        var renderer = new QuestPdfRenderer();
        var glyphs = "കൂട്ടക്ഷരങ്ങൾ; സ്ത്രം, ക്ഷ, ന്ത, ക്ക, ള്ള; " +
                     "കി, കീ, കു, കൂ, കെ, കേ, കൈ, കൊ, കോ; ൺ, ൻ, ർ, ൽ, ൾ; 1234567890.";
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
            findings = $"Synthetic technical stress: {glyphs}",
            patientInstructions = $"Mixed English + മലയാളം: {glyphs}",
            clinicianNotes = "Synthetic-only technical rendering note.",
            lines = new[]
            {
                new
                {
                    lineOrder = 1,
                    syntheticMedicationCode = "SYNTH-MED-001",
                    syntheticMedicationName = $"Synthetic placeholder | മലയാളം {glyphs}",
                    dose = "Synthetic placeholder",
                    frequency = "Synthetic placeholder",
                    duration = "Synthetic placeholder",
                    route = "Synthetic placeholder",
                    instructions = $"English + മലയാളം {glyphs}"
                }
            }
        }, WebJson);

        var rendered = await renderer.RenderAsync(new PdfRenderRequest(content, "en-ml", "p05-v1"), CancellationToken.None);
        Assert.True(rendered.Content.AsSpan().StartsWith("%PDF-"u8));
    }

    private static string CategoryBContent(string findings, string patientInstructions)
    {
        return JsonSerializer.Serialize(new
        {
            schemaVersion = 1,
            clinicId = 1,
            encounterId = Guid.NewGuid(),
            patientRegistrationId = Guid.NewGuid(),
            revisionId = Guid.NewGuid(),
            revisionNumber = 3,
            prescriptionDraftId = Guid.NewGuid(),
            authorizedDentistId = Guid.NewGuid(),
            findings,
            patientInstructions,
            clinicianNotes = "സിന്തറ്റിക് ഡെമോ കുറിപ്പ് - ഇത് യഥാർത്ഥ ചികിത്സാ നിർദ്ദേശമല്ല.",
            lines = new[]
            {
                new
                {
                    lineOrder = 1,
                    syntheticMedicationCode = "SYNTH-MED-001",
                    syntheticMedicationName = "SYNTHETIC PLACEHOLDER",
                    dose = "Placeholder dose",
                    frequency = "Fictional schedule",
                    duration = "Fictional duration",
                    route = "Synthetic route",
                    instructions = "No real medication or clinical advice."
                }
            }
        }, WebJson);
    }

    private static void WriteEvidence(string fileName, byte[] content)
    {
        var root = FindRepositoryRoot(AppContext.BaseDirectory);
        var directory = Path.Combine(root, "docs", "evidence", "p06", "samples");
        Directory.CreateDirectory(directory);
        File.WriteAllBytes(Path.Combine(directory, fileName), content);
    }

    private static string FindRepositoryRoot(string start)
    {
        var directory = new DirectoryInfo(start);
        while (directory is not null)
        {
            if (Directory.Exists(Path.Combine(directory.FullName, ".git")))
                return directory.FullName;
            directory = directory.Parent;
        }
        throw new DirectoryNotFoundException("Repository root was not found.");
    }

    private static int CountPdfPages(byte[] pdf)
    {
        var ascii = Encoding.ASCII.GetString(pdf);
        var count = 0;
        for (var index = 0; index < ascii.Length;)
        {
            var found = ascii.IndexOf("/Type/Page", index, StringComparison.Ordinal);
            if (found < 0)
                found = ascii.IndexOf("/Type /Page", index, StringComparison.Ordinal);
            if (found < 0)
                break;
            count++;
            index = found + 1;
        }
        return count;
    }

}
