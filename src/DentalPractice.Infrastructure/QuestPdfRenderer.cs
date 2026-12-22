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
                page.Background().AlignCenter().AlignMiddle().Rotate(-30)
                    .Text("SYNTHETIC ONLY - NOT FOR CLINICAL USE")
                    .FontFamily("Noto Sans").FontSize(22).FontColor(Colors.Grey.Lighten3).SemiBold();
                page.Header().Column(column =>
                {
                    column.Item().Text("Synthetic Dental Clinic - Demo Only | സിന്തറ്റിക് ഡെന്റൽ ക്ലിനിക് (ഡെമോ മാത്രം)")
                        .FontFamily("Noto Sans Malayalam").FontSize(12).SemiBold().FontColor(Colors.Blue.Darken2);
                    column.Item().Text(bilingual
                        ? "Approved Prescription | അംഗീകരിച്ച മരുന്ന് കുറിപ്പടി"
                        : "Approved Prescription").FontFamily("Noto Sans Malayalam").FontSize(18).SemiBold();
                    column.Item().Text("SYNTHETIC ONLY - NOT FOR CLINICAL USE").FontSize(11).Bold().FontColor(Colors.Red.Medium);
                    column.Item().Text($"Revision / പുനരവലോകനം: {snapshot.RevisionNumber}  |  Approval reference / അംഗീകാര റഫറൻസ്: {request.ApprovalSnapshotId?.ToString("N") ?? "Not supplied"}")
                        .FontSize(8).FontColor(Colors.Grey.Darken1);
                });
                page.Content().PaddingVertical(16).Column(column =>
                {
                    column.Spacing(8);
                    column.Item().Text(bilingual
                        ? $"Patient Reference / രോഗിയുടെ റഫറൻസ് നമ്പർ: {snapshot.PatientRegistrationId:N}"
                        : $"Patient reference: {snapshot.PatientRegistrationId:N}");
                    column.Item().Text(bilingual
                        ? $"Consultation Reference / പരിശോധനാ റഫറൻസ്: {snapshot.EncounterId:N}"
                        : $"Consultation reference: {snapshot.EncounterId:N}");
                    var consultationDate = request.ConsultationDateUtc;
                    column.Item().Text(bilingual
                        ? $"Consultation Date / പരിശോധനാ തീയതി: {FormatDate(consultationDate)}"
                        : $"Consultation date: {FormatDate(consultationDate)}");
                    column.Item().Text(bilingual
                        ? $"Clinical Findings / പരിശോധനയിലെ കണ്ടെത്തലുകൾ: {snapshot.Findings}"
                        : $"Clinical findings: {snapshot.Findings}");
                    column.Item().Text(bilingual
                        ? $"Patient Instructions / രോഗിക്കുള്ള നിർദ്ദേശങ്ങൾ: {snapshot.PatientInstructions}"
                        : $"Patient Instructions: {snapshot.PatientInstructions}");
                    column.Item().Text(bilingual
                        ? $"Clinician Notes / ഡോക്ടറുടെ കുറിപ്പുകൾ: {snapshot.ClinicianNotes}"
                        : $"Clinician notes: {snapshot.ClinicianNotes}");
                    column.Item().EnsureSpace(140).Table(table =>
                    {
                        table.ColumnsDefinition(columns =>
                        {
                            columns.RelativeColumn(2);
                            columns.RelativeColumn(1);
                            columns.RelativeColumn(1.2f);
                            columns.RelativeColumn(1.5f);
                            columns.RelativeColumn(0.8f);
                            columns.RelativeColumn(1.7f);
                        });
                        table.Header(header =>
                        {
                            header.Cell().ColumnSpan(6).Element(TableHeaderCell).Text(bilingual
                                ? "Medication Details / മരുന്നുകളുടെ വിവരങ്ങൾ"
                                : "Medication details").Bold();
                            header.Cell().Element(TableHeaderCell).Text(bilingual ? "Medication Name / മരുന്നിന്റെ പേര്" : "Medication name");
                            header.Cell().Element(TableHeaderCell).Text(bilingual ? "Dosage / അളവ്" : "Dosage");
                            header.Cell().Element(TableHeaderCell).Text(bilingual ? "Frequency / ആവൃത്തി" : "Frequency");
                            header.Cell().Element(TableHeaderCell).Text(bilingual ? "Duration / കാലയളവ്" : "Duration");
                            header.Cell().Element(TableHeaderCell).Text(bilingual ? "Route / രീതി" : "Route");
                            header.Cell().Element(TableHeaderCell).Text(bilingual ? "Additional Instructions / കൂടുതൽ നിർദ്ദേശങ്ങൾ" : "Additional instructions");
                        });
                        foreach (var line in snapshot.Lines)
                        {
                            table.Cell().ColumnSpan(6).Element(container => container.ShowEntire()).Row(row =>
                            {
                                row.RelativeItem(2).Element(TableBodyCell).Text(line.SyntheticMedicationName ?? line.SyntheticMedicationCode ?? "SYNTHETIC PLACEHOLDER");
                                row.RelativeItem(1).Element(TableBodyCell).Text(line.Dose ?? "—");
                                row.RelativeItem(1.2f).Element(TableBodyCell).Text(line.Frequency ?? "—");
                                row.RelativeItem(1.5f).Element(TableBodyCell).Text(line.Duration ?? "—");
                                row.RelativeItem(0.8f).Element(TableBodyCell).Text(line.Route ?? "—");
                                row.RelativeItem(1.7f).Element(TableBodyCell).Text(line.Instructions ?? "—");
                            });
                        }
                    });
                    column.Item().Text(bilingual
                        ? $"Approved By / അംഗീകരിച്ചത്: {snapshot.AuthorizedDentistId:N}"
                        : $"Approved by: {snapshot.AuthorizedDentistId:N}");
                    column.Item().Text(bilingual
                        ? $"Approval Date / അംഗീകരിച്ച തീയതി: {FormatDate(request.ApprovedAtUtc)}"
                        : $"Approval date: {FormatDate(request.ApprovedAtUtc)}");
                    column.Item().Text("This document reproduces immutable approved snapshot content. It is not a new prescription or clinical recommendation.")
                        .Italic();
                });
                page.Footer().AlignCenter().Column(column =>
                {
                    column.Item().Text(text =>
                    {
                        text.Span("Page ");
                        text.CurrentPageNumber();
                        text.Span(" of ");
                        text.TotalPages();
                        text.Span(" | Approval reference: ").SemiBold();
                        text.Span(request.ApprovalSnapshotId?.ToString("N") ?? "Not supplied");
                        text.Span(" | Approved by: ");
                        text.Span(snapshot.AuthorizedDentistId.ToString("N"));
                    });
                    column.Item().Text("SYNTHETIC ONLY - NOT FOR CLINICAL USE - Fictional demo data");
                });
            });
        }).GeneratePdf();

        if (pdf.Length < 8 || !pdf.AsSpan(0, 5).SequenceEqual("%PDF-"u8))
            throw new InvalidDataException("PDF renderer returned an invalid document.");

        return Task.FromResult(new PdfRenderResult(pdf));
    }

    private static IContainer TableHeaderCell(IContainer container)
        => container.Border(0.5f).BorderColor(Colors.Grey.Lighten1).Background(Colors.Grey.Lighten3).Padding(4);

    private static IContainer TableBodyCell(IContainer container)
        => container.Border(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(4);

    private static string FormatDate(DateTimeOffset? value)
        => value.HasValue ? value.Value.ToUniversalTime().ToString("yyyy-MM-dd HH:mm 'UTC'") : "Not supplied";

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
