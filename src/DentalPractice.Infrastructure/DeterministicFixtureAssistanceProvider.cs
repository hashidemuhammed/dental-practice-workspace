using System.Globalization;
using DentalPractice.Application;
using System.Text;

namespace DentalPractice.Infrastructure;

public sealed class DeterministicFixtureAssistanceProvider : IAssistanceProvider
{
    public Task<ClericalWordingProviderResponse> ProposeClericalWordingAsync(
        ClericalWordingProviderRequest request,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ThrowForConfiguredMode(request.Context.Model);

        if (IsBudgetMode(request.Context.Model))
        {
            return Task.FromResult(new ClericalWordingProviderResponse(
                1, new Dictionary<string, string>(), [], [], 1, "BudgetExhausted", "fixture_budget_exhausted"));
        }

        if (IsMalformedMode(request.Context.Model))
            return Task.FromResult(new ClericalWordingProviderResponse(0, new Dictionary<string, string>(), [], [], 1));

        var proposed = request.SourceFields
            .Where(field => !string.IsNullOrEmpty(field.Text))
            .ToDictionary(field => field.FieldKey, field => field.Text, StringComparer.Ordinal);
        if (IsFabricatedMode(request.Context.Model))
        {
            var firstKey = proposed.Keys.FirstOrDefault();
            if (firstKey is not null)
                proposed[firstKey] = string.Concat(proposed[firstKey], " 999");
        }

        if (IsUnknownFieldMode(request.Context.Model))
            proposed["Diagnosis"] = "unsupported";

        var citations = request.SourceFields
            .Where(field => !string.IsNullOrEmpty(field.Text))
            .Select(field => new LiteralCaptureCandidate(
                field.FieldKey,
                field.StartCodePoint,
                field.EndCodePoint,
                false,
                null,
                field.Text))
            .ToArray();

        return Task.FromResult(new ClericalWordingProviderResponse(1, proposed, citations, [], 0));
    }

    public Task<LiteralCaptureProviderResponse> CaptureLiteralFieldsAsync(
        LiteralCaptureProviderRequest request,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ThrowForConfiguredMode(request.Context.Model);

        if (IsBudgetMode(request.Context.Model))
            return Task.FromResult(new LiteralCaptureProviderResponse(1, [], 1, "BudgetExhausted", "fixture_budget_exhausted"));
        if (IsMalformedMode(request.Context.Model))
            return Task.FromResult(new LiteralCaptureProviderResponse(0, [], 1));

        var candidates = request.SourceFields
            .Where(field => !string.IsNullOrEmpty(field.Text))
            .Select(field => new LiteralCaptureCandidate(
                field.FieldKey,
                field.StartCodePoint,
                field.EndCodePoint,
                IsAmbiguousMode(request.Context.Model),
                IsAmbiguousMode(request.Context.Model) ? "fixture_ambiguous_span" : null,
                field.Text))
            .ToList();

        if (IsSplitGraphemeMode(request.Context.Model))
        {
            var split = FindSplitGraphemeCandidate(request.SourceFields);
            if (split is not null)
                candidates = [split];
        }

        if (IsFabricatedMode(request.Context.Model) && candidates.Count > 0)
            candidates[0] = candidates[0] with { ProviderText = "Fabricated fixture value 999" };

        if (IsUnknownFieldMode(request.Context.Model))
            candidates.Add(new LiteralCaptureCandidate("MedicationDose", 0, 1, false, null));

        return Task.FromResult(new LiteralCaptureProviderResponse(1, candidates, 0));
    }

    private static void ThrowForConfiguredMode(string model)
    {
        if (model == "fixture-failure")
            throw new AssistanceProviderException("fixture_provider_failure");
    }

    private static bool IsBudgetMode(string model) => model == "fixture-budget-exhausted";
    private static bool IsMalformedMode(string model) => model == "fixture-malformed";
    private static bool IsAmbiguousMode(string model) => model == "fixture-ambiguous";
    private static bool IsFabricatedMode(string model) => model == "fixture-fabricated";
    private static bool IsSplitGraphemeMode(string model) => model == "fixture-split-grapheme";
    private static bool IsUnknownFieldMode(string model) => model == "fixture-unknown-field";

    private static LiteralCaptureCandidate? FindSplitGraphemeCandidate(
        IReadOnlyList<AssistanceSourceField> fields)
    {
        foreach (var field in fields)
        {
            var runes = field.Text.EnumerateRunes().ToArray();
            for (var index = 1; index < runes.Length; index++)
            {
                var category = Rune.GetUnicodeCategory(runes[index]);
                if (category is UnicodeCategory.NonSpacingMark
                    or UnicodeCategory.SpacingCombiningMark
                    or UnicodeCategory.EnclosingMark
                    || runes[index].Value is 0x200C or 0x200D or 0x0D4D)
                {
                    return new LiteralCaptureCandidate(
                        field.FieldKey,
                        field.StartCodePoint + index,
                        field.EndCodePoint,
                        false,
                        null,
                        field.Text);
                }
            }
        }

        return null;
    }
}
