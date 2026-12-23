using System.Globalization;
using System.Text;

namespace DentalPractice.Application;

public sealed record LiteralSpanCandidate(
    string FieldKey,
    int StartCodePoint,
    int EndCodePoint,
    bool IsAmbiguous,
    string? AmbiguityReason);

public sealed record ValidatedLiteralSpan(
    string FieldKey,
    int StartCodePoint,
    int EndCodePoint,
    string CopiedVerbatimText);

public sealed record RejectedLiteralSpan(
    string FieldKey,
    int StartCodePoint,
    int EndCodePoint,
    string ReasonCode);

public sealed record BilingualSpanValidationResult(
    IReadOnlyList<ValidatedLiteralSpan> Accepted,
    IReadOnlyList<RejectedLiteralSpan> Rejected);

public static class BilingualSpanValidator
{
    public static BilingualSpanValidationResult ValidateAndCopy(
        string sourceText,
        IReadOnlyList<LiteralSpanCandidate> candidates,
        IReadOnlySet<string> allowedFieldKeys)
    {
        ArgumentNullException.ThrowIfNull(sourceText);
        ArgumentNullException.ThrowIfNull(candidates);
        ArgumentNullException.ThrowIfNull(allowedFieldKeys);

        var runes = sourceText.EnumerateRunes().ToArray();
        var runeStarts = GetRuneUtf16Starts(sourceText, runes.Length);
        var clusterBoundaries = GetGraphemeBoundaries(sourceText, runeStarts, runes.Length);
        var rejected = new List<RejectedLiteralSpan>();
        var eligible = new List<LiteralSpanCandidate>();

        foreach (var candidate in candidates)
        {
            if (!allowedFieldKeys.Contains(candidate.FieldKey))
            {
                rejected.Add(Reject(candidate, "unknown_field"));
                continue;
            }

            if (candidate.IsAmbiguous)
            {
                rejected.Add(Reject(candidate, "ambiguous_span"));
                continue;
            }

            if (candidate.StartCodePoint < 0
                || candidate.EndCodePoint <= candidate.StartCodePoint
                || candidate.EndCodePoint > runes.Length)
            {
                rejected.Add(Reject(candidate, "span_out_of_range"));
                continue;
            }

            if (!clusterBoundaries.Contains(candidate.StartCodePoint)
                || !clusterBoundaries.Contains(candidate.EndCodePoint))
            {
                rejected.Add(Reject(candidate, "split_grapheme"));
                continue;
            }

            eligible.Add(candidate);
        }

        var duplicateFields = eligible
            .GroupBy(candidate => candidate.FieldKey, StringComparer.Ordinal)
            .Where(group => group.Count() > 1)
            .Select(group => group.Key)
            .ToHashSet(StringComparer.Ordinal);
        foreach (var candidate in eligible.Where(candidate => duplicateFields.Contains(candidate.FieldKey)))
            rejected.Add(Reject(candidate, "duplicate_field_candidate"));
        eligible.RemoveAll(candidate => duplicateFields.Contains(candidate.FieldKey));

        var overlapping = new HashSet<int>();
        for (var left = 0; left < eligible.Count; left++)
        {
            for (var right = left + 1; right < eligible.Count; right++)
            {
                if (eligible[left].StartCodePoint < eligible[right].EndCodePoint
                    && eligible[right].StartCodePoint < eligible[left].EndCodePoint)
                {
                    overlapping.Add(left);
                    overlapping.Add(right);
                }
            }
        }

        var accepted = new List<ValidatedLiteralSpan>();
        for (var index = 0; index < eligible.Count; index++)
        {
            var candidate = eligible[index];
            if (overlapping.Contains(index))
            {
                rejected.Add(Reject(candidate, "overlapping_span"));
                continue;
            }

            var startUtf16 = runeStarts[candidate.StartCodePoint];
            var endUtf16 = candidate.EndCodePoint == runes.Length
                ? sourceText.Length
                : runeStarts[candidate.EndCodePoint];
            accepted.Add(new ValidatedLiteralSpan(
                candidate.FieldKey,
                candidate.StartCodePoint,
                candidate.EndCodePoint,
                sourceText[startUtf16..endUtf16]));
        }

        return new BilingualSpanValidationResult(accepted, rejected);
    }

    private static int[] GetRuneUtf16Starts(string value, int runeCount)
    {
        var starts = new int[runeCount + 1];
        var index = 0;
        var runeIndex = 0;
        foreach (var rune in value.EnumerateRunes())
        {
            starts[runeIndex++] = index;
            index += rune.Utf16SequenceLength;
        }
        starts[runeCount] = value.Length;
        return starts;
    }

    private static HashSet<int> GetGraphemeBoundaries(
        string value,
        IReadOnlyList<int> runeStarts,
        int runeCount)
    {
        var boundaries = new HashSet<int> { 0, runeCount };
        foreach (var utf16Start in StringInfo.ParseCombiningCharacters(value))
        {
            var runeIndex = Array.BinarySearch(runeStarts.ToArray(), utf16Start);
            if (runeIndex >= 0)
                boundaries.Add(runeIndex);
        }

        var runes = value.EnumerateRunes().ToArray();
        foreach (var boundary in boundaries.ToArray())
        {
            if (!IsDeterministicClusterBoundary(runes, boundary))
                boundaries.Remove(boundary);
        }
        boundaries.Add(0);
        boundaries.Add(runeCount);
        return boundaries;
    }

    private static bool IsDeterministicClusterBoundary(IReadOnlyList<Rune> runes, int boundary)
    {
        if (boundary <= 0 || boundary >= runes.Count)
            return true;

        var previous = runes[boundary - 1];
        var current = runes[boundary];
        var currentCategory = Rune.GetUnicodeCategory(current);
        return current.Value is not (0x200C or 0x200D or 0x0D4D)
            && previous.Value is not (0x200C or 0x200D or 0x0D4D)
            && currentCategory is not (
                UnicodeCategory.NonSpacingMark
                or UnicodeCategory.SpacingCombiningMark
                or UnicodeCategory.EnclosingMark);
    }

    private static RejectedLiteralSpan Reject(LiteralSpanCandidate candidate, string reasonCode)
        => new(candidate.FieldKey, candidate.StartCodePoint, candidate.EndCodePoint, reasonCode);
}

public static class AssistanceCanonicalSource
{
    public static string Build(string findings, string patientInstructions)
        => string.Concat(findings, "\n", patientInstructions);

    public static IReadOnlyList<AssistanceSourceField> GetFields(string findings, string patientInstructions)
    {
        var findingsLength = findings.EnumerateRunes().Count();
        var instructionsLength = patientInstructions.EnumerateRunes().Count();
        return
        [
            new AssistanceSourceField("Findings", findings, 0, findingsLength),
            new AssistanceSourceField("PatientInstructions", patientInstructions, findingsLength + 1, findingsLength + 1 + instructionsLength)
        ];
    }

    public static string Sha256(string sourceText)
        => Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(sourceText)));
}
