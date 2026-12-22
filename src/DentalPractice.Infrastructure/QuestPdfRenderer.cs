using System.Text.Json;
using DentalPractice.Application;
using QuestPDF.Drawing;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace DentalPractice.Infrastructure;

public sealed class QuestPdfRenderer : IPdfRenderer
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly object FontLock = new();
    private static bool fontsRegistered;

    public QuestPdfRenderer()
    {
        QuestPDF.Settings.License = LicenseType.Evaluation;
        RegisterFonts();
    }

    public Task<PdfRenderResult> RenderAsync(PdfRenderRequest request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (request.TemplateVersion != "p05-v1" || request.Locale is not ("en" or "en-ml"))
            throw new InvalidOperationException("Unsupported protected-document template or locale.");

        var bilingual = request.Locale == "en-ml";
        var snapshot = JsonSerializer.Deserialize<ApprovedPrescriptionContent>(request.ContentSnapshotJson, JsonOptions)
            ?? throw new InvalidDataException("Approved prescription content snapshot is invalid.");
        if (snapshot.SchemaVersion != 1)
            throw new InvalidDataException("Approved prescription content schema is unsupported.");

        var pdf = Document.Create(document =>
        {
            document.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(36);
                page.DefaultTextStyle(style => style.FontFamily("Noto Sans Malayalam").FontSize(10));
                page.Header().Column(column =>
                {
                    column.Item().Text(bilingual
                        ? "Approved Prescription | അംഗീകരിച്ച കുറിപ്പടി"
                        : "Approved Prescription").FontFamily("Noto Sans Malayalam").FontSize(18).SemiBold();
                    column.Item().Text("SYNTHETIC ONLY — NOT FOR CLINICAL USE").FontSize(11).Bold().FontColor(Colors.Red.Medium);
                });
                page.Content().PaddingVertical(16).Column(column =>
                {
                    column.Spacing(8);
                    column.Item().Text(bilingual
                        ? $"Patient reference | രോഗി: {snapshot.PatientRegistrationId:N}"
                        : $"Patient reference: {snapshot.PatientRegistrationId:N}");
                    column.Item().Text(bilingual
                        ? $"Encounter reference | സന്ദർശനം: {snapshot.EncounterId:N}"
                        : $"Encounter reference: {snapshot.EncounterId:N}");
                    column.Item().Text(bilingual
                        ? $"Findings | കണ്ടെത്തലുകൾ: {snapshot.Findings}"
                        : $"Findings: {snapshot.Findings}");
                    column.Item().Text(bilingual
                        ? $"Patient instructions | രോഗിക്കുള്ള നിർദ്ദേശങ്ങൾ: {snapshot.PatientInstructions}"
                        : $"Patient instructions: {snapshot.PatientInstructions}");
                    column.Item().Text(bilingual
                        ? $"Clinician notes | ഡോക്ടറുടെ കുറിപ്പുകൾ: {snapshot.ClinicianNotes}"
                        : $"Clinician notes: {snapshot.ClinicianNotes}");
                    column.Item().Text(bilingual
                        ? "Medication lines | മരുന്നുകളുടെ വിവരങ്ങൾ"
                        : "Medication lines").Bold();
                    foreach (var line in snapshot.Lines)
                    {
                        column.Item().BorderBottom(1).BorderColor(Colors.Grey.Lighten2).PaddingBottom(4).Column(item =>
                        {
                            item.Item().Text($"#{line.LineOrder} {line.SyntheticMedicationName ?? line.SyntheticMedicationCode ?? "Unspecified synthetic medication"}");
                            item.Item().Text($"Dose: {line.Dose ?? "—"} | Frequency: {line.Frequency ?? "—"} | Duration: {line.Duration ?? "—"}");
                            item.Item().Text($"Route: {line.Route ?? "—"} | Instructions: {line.Instructions ?? "—"}");
                        });
                    }
                    column.Item().Text($"Approved by dentist reference: {snapshot.AuthorizedDentistId:N}");
                    column.Item().Text("This document reproduces approved snapshot content. It is not a new prescription or clinical recommendation.").Italic();
                });
                page.Footer().AlignCenter().Text("SYNTHETIC ONLY — NOT FOR CLINICAL USE");
            });
        }).GeneratePdf();

        if (pdf.Length < 8 || !pdf.AsSpan(0, 5).SequenceEqual("%PDF-"u8))
            throw new InvalidDataException("PDF renderer returned an invalid document.");

        return Task.FromResult(new PdfRenderResult(pdf));
    }

    private static void RegisterFonts()
    {
        lock (FontLock)
        {
            if (fontsRegistered)
                return;

            var fontDirectory = Path.Combine(AppContext.BaseDirectory, "Fonts");
            foreach (var name in new[] { "NotoSans.ttf", "NotoSansMalayalam.ttf" })
            {
                var path = Path.Combine(fontDirectory, name);
                FontManager.RegisterFontFromFile(path);
            }

            fontsRegistered = true;
        }
    }

    private sealed record ApprovedPrescriptionContent(
        int SchemaVersion,
        int ClinicId,
        Guid EncounterId,
        Guid PatientRegistrationId,
        Guid RevisionId,
        int RevisionNumber,
        Guid PrescriptionDraftId,
        Guid AuthorizedDentistId,
        string Findings,
        string PatientInstructions,
        string ClinicianNotes,
        IReadOnlyList<ApprovedMedicationLine> Lines);

    private sealed record ApprovedMedicationLine(
        int LineOrder,
        string? SyntheticMedicationCode,
        string? SyntheticMedicationName,
        string? Dose,
        string? Frequency,
        string? Duration,
        string? Route,
        string? Instructions);
}
