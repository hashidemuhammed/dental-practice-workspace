using DentalPractice.Application;
using DentalPractice.Infrastructure;

namespace DentalPractice.Tests;

public sealed class P06HeldOutBilingualEvaluationTests
{
    private static readonly IReadOnlySet<string> AllowedFields = new HashSet<string>(StringComparer.Ordinal)
    {
        "Findings",
        "PatientInstructions",
        "ClinicianNotes"
    };

    [Fact]
    public async Task HeldOutSyntheticLanguagesAndSpanEdges_MatchExpectedDecisions()
    {
        var provider = new DeterministicFixtureAssistanceProvider();
        var accepted = 0;
        var rejected = 0;

        var languageFixtures = new[]
        {
            (Locale: "en", Findings: "Synthetic admin reference 204; review window 10:30.", Instructions: "Record only; no clinical advice."),
            (Locale: "ml", Findings: "കൂട്ടക്ഷരങ്ങൾ: സ്ത്രം, ക്ഷ, ന്ത, ക്ക, ള്ള. ചിഹ്നങ്ങൾ: കി, കീ, കു, കൂ, കെ, കേ, കൈ, കൊ, കോ. ചില്ലുകൾ: ൺ, ൻ, ർ, ൽ, ൾ.", Instructions: "സിന്തറ്റിക് രേഖ മാത്രം."),
            (Locale: "en-ml", Findings: "Reference 204; കൂട്ടക്ഷരങ്ങൾ, പരിശോധന സമയം.", Instructions: "Synthetic note / മലയാള കുറിപ്പ്.")
        };

        foreach (var fixture in languageFixtures)
        {
            var sourceFields = AssistanceCanonicalSource.GetFields(fixture.Findings, fixture.Instructions);
            var sourceText = AssistanceCanonicalSource.Build(fixture.Findings, fixture.Instructions);
            var response = await provider.ProposeClericalWordingAsync(
                new ClericalWordingProviderRequest(
                    new AssistanceProviderContext("deterministic-fixture-v1", fixture.Locale, 2000, 2000),
                    sourceText,
                    sourceFields),
                CancellationToken.None);
            var validation = BilingualSpanValidator.ValidateAndCopy(
                sourceText,
                response.Citations.Select(citation => new LiteralSpanCandidate(
                    citation.FieldKey,
                    citation.StartCodePoint,
                    citation.EndCodePoint,
                    citation.IsAmbiguous,
                    citation.AmbiguityReason)).ToArray(),
                AllowedFields);

            Assert.Equal(2, validation.Accepted.Count);
            Assert.Empty(validation.Rejected);
            Assert.All(validation.Accepted, span =>
                Assert.Equal(sourceFields.Single(field => field.FieldKey == span.FieldKey).Text, span.CopiedVerbatimText));
            Assert.Equal(sourceFields.ToDictionary(field => field.FieldKey, field => field.Text),
                response.ProposedFields);
            accepted++;
        }

        var conjunctSource = AssistanceCanonicalSource.Build("ക്ഷ", "");
        var conjunctResult = BilingualSpanValidator.ValidateAndCopy(
            conjunctSource,
            [new LiteralSpanCandidate("Findings", 0, 2, false, null)],
            AllowedFields);
        Assert.Contains(conjunctResult.Rejected, item => item.ReasonCode == "split_grapheme");
        rejected++;

        var vowelSource = AssistanceCanonicalSource.Build("കി", "");
        var vowelResult = BilingualSpanValidator.ValidateAndCopy(
            vowelSource,
            [new LiteralSpanCandidate("Findings", 0, 1, false, null)],
            AllowedFields);
        Assert.Contains(vowelResult.Rejected, item => item.ReasonCode == "split_grapheme");
        rejected++;

        var ambiguousSource = AssistanceCanonicalSource.Build("Synthetic capture 204", "");
        var ambiguousEnd = AssistanceCanonicalSource.GetFields("Synthetic capture 204", "").First().EndCodePoint;
        var ambiguousResult = BilingualSpanValidator.ValidateAndCopy(
            ambiguousSource,
            [new LiteralSpanCandidate("Findings", 0, ambiguousEnd, true, "multiple_matches")],
            AllowedFields);
        Assert.Contains(ambiguousResult.Rejected, item => item.ReasonCode == "ambiguous_span");
        rejected++;

        var overlappingSource = AssistanceCanonicalSource.Build("Alpha", "Beta");
        var overlappingResult = BilingualSpanValidator.ValidateAndCopy(
            overlappingSource,
            [
                new LiteralSpanCandidate("Findings", 0, 5, false, null),
                new LiteralSpanCandidate("PatientInstructions", 0, 5, false, null)
            ],
            AllowedFields);
        Assert.Equal(2, overlappingResult.Rejected.Count);
        Assert.All(overlappingResult.Rejected, item => Assert.Equal("overlapping_span", item.ReasonCode));
        rejected++;

        Assert.Equal(3, accepted);
        Assert.Equal(4, rejected);
    }
}
