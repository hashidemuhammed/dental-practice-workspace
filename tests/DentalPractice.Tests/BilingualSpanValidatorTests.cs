using DentalPractice.Application;

namespace DentalPractice.Tests;

public sealed class BilingualSpanValidatorTests
{
    private static readonly HashSet<string> AllowedFields = new(StringComparer.Ordinal)
    {
        "Findings"
    };

    [Fact]
    public void ValidateAndCopy_UsesUnicodeCodePointsAndPreservesVerbatimText()
    {
        const string source = "A👩‍⚕️കി";
        var result = BilingualSpanValidator.ValidateAndCopy(
            source,
            [new LiteralSpanCandidate("Findings", 1, 5, false, null)],
            AllowedFields);

        var accepted = Assert.Single(result.Accepted);
        Assert.Equal("👩‍⚕️", accepted.CopiedVerbatimText);
        Assert.Empty(result.Rejected);
    }

    [Theory]
    [InlineData(1, 3)]
    [InlineData(2, 3)]
    public void ValidateAndCopy_RejectsMalayalamViramaSplit(int start, int end)
    {
        var result = BilingualSpanValidator.ValidateAndCopy(
            "ക്ഷ",
            [new LiteralSpanCandidate("Findings", start, end, false, null)],
            AllowedFields);

        Assert.Empty(result.Accepted);
        Assert.Equal("split_grapheme", Assert.Single(result.Rejected).ReasonCode);
    }

    [Fact]
    public void ValidateAndCopy_RejectsAmbiguousOverlappingAndUnknownCandidates()
    {
        var result = BilingualSpanValidator.ValidateAndCopy(
            "synthetic source",
            [
                new LiteralSpanCandidate("Findings", 0, 9, false, null),
                new LiteralSpanCandidate("PatientInstructions", 4, 10, false, null),
                new LiteralSpanCandidate("Findings", 10, 16, true, "unclear"),
                new LiteralSpanCandidate("MedicationDose", 0, 9, false, null)
            ],
            new HashSet<string>(["Findings", "PatientInstructions"], StringComparer.Ordinal));

        Assert.Empty(result.Accepted);
        Assert.Equal(4, result.Rejected.Count);
        Assert.Equal(2, result.Rejected.Count(candidate => candidate.ReasonCode == "overlapping_span"));
        Assert.Contains(result.Rejected, candidate => candidate.ReasonCode == "ambiguous_span");
        Assert.Contains(result.Rejected, candidate => candidate.ReasonCode == "unknown_field");
    }

    [Fact]
    public void ValidateAndCopy_RejectsMultipleSpansForTheSameField()
    {
        var result = BilingualSpanValidator.ValidateAndCopy(
            "first second",
            [
                new LiteralSpanCandidate("Findings", 0, 5, false, null),
                new LiteralSpanCandidate("Findings", 6, 12, false, null)
            ],
            AllowedFields);

        Assert.Empty(result.Accepted);
        Assert.Equal(2, result.Rejected.Count);
        Assert.All(result.Rejected, candidate => Assert.Equal("duplicate_field_candidate", candidate.ReasonCode));
    }
}
