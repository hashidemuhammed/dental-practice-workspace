using System.Diagnostics;
using System.Net;
using System.Text;
using System.Text.Json;
using DentalPractice.Application;
using DentalPractice.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using Xunit.Abstractions;

namespace DentalPractice.Tests;

public sealed class GeminiRestAssistanceProviderTests(ITestOutputHelper output)
{
    private const string TestApiKey = "offline-test-key-never-a-real-credential";
    private const string TestModel = "offline-synthetic-model";
    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);

    [Theory]
    [InlineData("en", "Synthetic review 12")]
    [InlineData("ml", "സിന്തറ്റിക് പരിശോധന 12")]
    [InlineData("en-ml", "Synthetic review 12 / സിന്തറ്റിക് പരിശോധന 12")]
    public async Task ClericalWording_UsesStructuredSchemaAndNeverPutsSecretInUri(
        string locale,
        string source)
    {
        Uri? capturedUri = null;
        string? capturedApiKey = null;
        string? capturedRequestBody = null;
        var responseJson = Envelope(ClericalOutput(source, source));
        var provider = CreateProvider(async (request, _) =>
        {
            capturedUri = request.RequestUri;
            capturedApiKey = request.Headers.GetValues("x-goog-api-key").Single();
            capturedRequestBody = await request.Content!.ReadAsStringAsync();
            return JsonResponse(responseJson);
        });

        var stopwatch = Stopwatch.StartNew();
        var result = await provider.ProposeClericalWordingAsync(
            ClericalRequest(source, locale), CancellationToken.None);
        stopwatch.Stop();

        Assert.Equal(1, result.SchemaVersion);
        Assert.Equal(source, result.ProposedFields["Findings"]);
        Assert.Single(result.Citations);
        Assert.DoesNotContain(TestApiKey, capturedUri!.ToString(), StringComparison.Ordinal);
        Assert.Equal(TestApiKey, capturedApiKey);
        Assert.DoesNotContain(TestApiKey, capturedRequestBody, StringComparison.Ordinal);
        Assert.Contains("\"responseMimeType\":\"application/json\"", capturedRequestBody, StringComparison.Ordinal);
        Assert.Contains("\"responseSchema\"", capturedRequestBody, StringComparison.Ordinal);
        Assert.Contains("\"maxOutputTokens\":2048", capturedRequestBody, StringComparison.Ordinal);
        using (var requestDocument = JsonDocument.Parse(capturedRequestBody!))
        {
            var prompt = requestDocument.RootElement
                .GetProperty("contents")[0]
                .GetProperty("parts")[0]
                .GetProperty("text")
                .GetString();
            using var promptDocument = JsonDocument.Parse(prompt!);
            Assert.Equal(source, promptDocument.RootElement.GetProperty("sourceText").GetString());
        }
        output.WriteLine($"Offline Gemini contract test latency: {stopwatch.ElapsedMilliseconds} ms; abstentions: {result.AbstentionCount}.");
    }

    [Fact]
    public async Task LiteralCapture_ParsesOnlyCodePointSpans_AndLeavesTextForServerSlicing()
    {
        const string source = "Synthetic ക്കൂട്ടം 42";
        var start = "Synthetic ".EnumerateRunes().Count();
        var end = source.EnumerateRunes().Count();
        var provider = CreateProvider((_, _) => Task.FromResult(JsonResponse(
            Envelope(new
            {
                schemaVersion = 1,
                candidates = new[]
                {
                    new
                    {
                        fieldKey = "Findings",
                        startCodePoint = start,
                        endCodePoint = end,
                        isAmbiguous = false
                    }
                },
                abstentionCount = 0
            }))));

        var result = await provider.CaptureLiteralFieldsAsync(
            LiteralRequest(source, "en-ml"), CancellationToken.None);

        var span = Assert.Single(result.Candidates);
        Assert.Equal("Findings", span.FieldKey);
        Assert.Null(span.ProviderText);
        Assert.Equal("ക്കൂട്ടം 42", BilingualSpanValidator.ValidateAndCopy(
            source,
            [new LiteralSpanCandidate(span.FieldKey, span.StartCodePoint, span.EndCodePoint, span.IsAmbiguous, span.AmbiguityReason)],
            new HashSet<string>(["Findings"], StringComparer.Ordinal)).Accepted.Single().CopiedVerbatimText);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "ProviderAuthFailed", "Failed")]
    [InlineData(HttpStatusCode.Forbidden, "ProviderAuthFailed", "Failed")]
    [InlineData(HttpStatusCode.TooManyRequests, "ProviderRateLimited", "BudgetExhausted")]
    [InlineData(HttpStatusCode.InternalServerError, "ProviderUnavailable", "Failed")]
    public async Task HttpFailures_AreRedactedAndFailClosed(
        HttpStatusCode status,
        string expectedCode,
        string expectedState)
    {
        const string sensitiveBody = "raw provider response with SyntheticSecret and offline-test-key";
        var provider = CreateProvider((_, _) => Task.FromResult(new HttpResponseMessage(status)
        {
            Content = new StringContent(sensitiveBody)
        }));

        var exception = await Assert.ThrowsAsync<AssistanceProviderException>(() =>
            provider.ProposeClericalWordingAsync(ClericalRequest("Synthetic source", "en"), CancellationToken.None));

        Assert.Equal(expectedCode, exception.RedactedCode);
        Assert.Equal(expectedState, exception.State);
        Assert.DoesNotContain(sensitiveBody, exception.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(TestApiKey, exception.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task MalformedEmptyAndOversizedResponses_AreRejectedWithoutRawBodyInErrors()
    {
        var malformedProvider = CreateProvider((_, _) => Task.FromResult(JsonResponse("{not-json")));
        var malformed = await Assert.ThrowsAsync<AssistanceProviderException>(() =>
            malformedProvider.CaptureLiteralFieldsAsync(LiteralRequest("Synthetic source", "en"), CancellationToken.None));
        Assert.Equal("MalformedProviderOutput", malformed.RedactedCode);
        Assert.Equal("Abstained", malformed.State);

        var emptyProvider = CreateProvider((_, _) => Task.FromResult(JsonResponse("""{"candidates":[]}""")));
        var empty = await Assert.ThrowsAsync<AssistanceProviderException>(() =>
            emptyProvider.CaptureLiteralFieldsAsync(LiteralRequest("Synthetic source", "en"), CancellationToken.None));
        Assert.Equal("MalformedProviderOutput", empty.RedactedCode);
        Assert.Equal("Abstained", empty.State);

        var oversizedProvider = CreateProvider((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent(new byte[256 * 1024 + 1])
        }));
        var oversized = await Assert.ThrowsAsync<AssistanceProviderException>(() =>
            oversizedProvider.CaptureLiteralFieldsAsync(LiteralRequest("Synthetic source", "en"), CancellationToken.None));
        Assert.Equal("ProviderResponseTooLarge", oversized.RedactedCode);
        Assert.Equal("Failed", oversized.State);
    }

    [Fact]
    public async Task SafetyBlocksAndUnknownStructuredFields_Abstain()
    {
        var safetyProvider = CreateProvider((_, _) => Task.FromResult(JsonResponse(
            """{"promptFeedback":{"blockReason":"SAFETY"},"candidates":[]}""")));
        var safety = await Assert.ThrowsAsync<AssistanceProviderException>(() =>
            safetyProvider.CaptureLiteralFieldsAsync(LiteralRequest("Synthetic source", "en"), CancellationToken.None));
        Assert.Equal("ProviderSafetyBlocked", safety.RedactedCode);
        Assert.Equal("Abstained", safety.State);

        var unknownProvider = CreateProvider((_, _) => Task.FromResult(JsonResponse(
            Envelope("""{"schemaVersion":1,"candidates":[],"abstentionCount":0,"diagnosis":"made up"}"""))));
        var unknown = await Assert.ThrowsAsync<AssistanceProviderException>(() =>
            unknownProvider.CaptureLiteralFieldsAsync(LiteralRequest("Synthetic source", "en"), CancellationToken.None));
        Assert.Equal("MalformedProviderOutput", unknown.RedactedCode);
        Assert.Equal("Abstained", unknown.State);
    }

    [Fact]
    public async Task UnexpectedProviderSuppliedTextOrControlFields_AreRejected()
    {
        var alteredSpanProvider = CreateProvider((_, _) => Task.FromResult(JsonResponse(
            Envelope("""{"schemaVersion":1,"candidates":[{"fieldKey":"Findings","startCodePoint":0,"endCodePoint":1,"isAmbiguous":false,"providerText":"rewritten"}],"abstentionCount":0}"""))));
        var alteredSpan = await Assert.ThrowsAsync<AssistanceProviderException>(() =>
            alteredSpanProvider.CaptureLiteralFieldsAsync(LiteralRequest("Synthetic source", "en"), CancellationToken.None));
        Assert.Equal("MalformedProviderOutput", alteredSpan.RedactedCode);
        Assert.Equal("Abstained", alteredSpan.State);

        var controlsProvider = CreateProvider((_, _) => Task.FromResult(JsonResponse(
            Envelope("""{"schemaVersion":1,"candidates":[],"abstentionCount":0,"disposition":"BudgetExhausted"}"""))));
        var controls = await Assert.ThrowsAsync<AssistanceProviderException>(() =>
            controlsProvider.CaptureLiteralFieldsAsync(LiteralRequest("Synthetic source", "en"), CancellationToken.None));
        Assert.Equal("MalformedProviderOutput", controls.RedactedCode);
    }

    [Fact]
    public async Task NetworkFailure_MapsToRedactedUnavailableCode()
    {
        var provider = CreateProvider((_, _) => throw new HttpRequestException("key and synthetic source must not escape"));
        var exception = await Assert.ThrowsAsync<AssistanceProviderException>(() =>
            provider.ProposeClericalWordingAsync(ClericalRequest("Synthetic source", "en"), CancellationToken.None));

        Assert.Equal("ProviderUnavailable", exception.RedactedCode);
        Assert.DoesNotContain("synthetic source", exception.ToString(), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(TestApiKey, exception.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ProviderTimeout_IsMappedToRedactedFailure()
    {
        var provider = CreateProvider(async (_, cancellationToken) =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK);
        }, timeoutSeconds: 5);

        var exception = await Assert.ThrowsAsync<AssistanceProviderException>(() =>
            provider.CaptureLiteralFieldsAsync(LiteralRequest("Synthetic source", "en"), CancellationToken.None));

        Assert.Equal("ProviderTimeout", exception.RedactedCode);
        Assert.Equal("Failed", exception.State);
    }

    [Fact]
    public void MissingSecretAndModel_AreDisabledWithoutFixtureFallback()
    {
        var settings = new AssistanceOptions
        {
            Provider = "gemini",
            EnableLiveGemini = true,
            GeminiModel = null
        };
        var config = new ConfigurationBuilder().AddInMemoryCollection().Build();
        var gemini = new GeminiRestAssistanceProvider(
            new HttpClient(new FakeHandler((_, _) => throw new InvalidOperationException("Should not send."))),
            config,
            Options.Create(settings));
        var resolver = new AssistanceProviderResolver(
            Options.Create(settings),
            config,
            new DeterministicFixtureAssistanceProvider(),
            gemini);

        var missingModel = resolver.Resolve(
            "gemini", string.Empty, "GEMINI_ENDPOINT_BASE", "GEMINI_API_KEY", 15, true);
        Assert.Null(missingModel.Provider);
        Assert.Equal("MissingModel", missingModel.ConfigurationState);
        Assert.Equal("ProviderNotConfigured", missingModel.DisabledReason);

        settings.GeminiModel = TestModel;
        var missingSecret = resolver.Resolve(
            "gemini", TestModel, "GEMINI_ENDPOINT_BASE", "GEMINI_API_KEY", 15, true);
        Assert.Null(missingSecret.Provider);
        Assert.Equal("MissingSecret", missingSecret.ConfigurationState);
        Assert.Null(resolver.Resolve("fixture", "deterministic-fixture-v1", null, null, 30, true).Provider);

        var configuredSettings = new AssistanceOptions
        {
            Provider = "gemini",
            EnableLiveGemini = true,
            GeminiModel = TestModel,
            GeminiTimeoutSeconds = 15
        };
        var configured = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["GEMINI_API_KEY"] = TestApiKey })
            .Build();
        var configuredGemini = new GeminiRestAssistanceProvider(
            new HttpClient(new FakeHandler((_, _) => Task.FromResult(JsonResponse("""{"candidates":[]}""")))),
            configured,
            Options.Create(configuredSettings));
        var configuredResolver = new AssistanceProviderResolver(
            Options.Create(configuredSettings),
            configured,
            new DeterministicFixtureAssistanceProvider(),
            configuredGemini);
        var ready = configuredResolver.Resolve(
            "gemini", TestModel, "GEMINI_ENDPOINT_BASE", "GEMINI_API_KEY", 9, true);
        Assert.IsType<GeminiRestAssistanceProvider>(ready.Provider);
        Assert.Equal(9, ready.TimeoutSeconds);
        Assert.Equal("Configured", ready.ConfigurationState);

        var modelMismatch = configuredResolver.Resolve(
            "gemini", "different-model", "GEMINI_ENDPOINT_BASE", "GEMINI_API_KEY", 15, true);
        Assert.Null(modelMismatch.Provider);
        Assert.Equal("ModelMismatch", modelMismatch.ConfigurationState);
        var disabledProfile = configuredResolver.Resolve(
            "gemini", TestModel, "GEMINI_ENDPOINT_BASE", "GEMINI_API_KEY", 15, false);
        Assert.Null(disabledProfile.Provider);
        Assert.Equal("ProviderDisabled", disabledProfile.DisabledReason);

        Assert.False(GeminiRestAssistanceProvider.IsAllowedEndpoint("http://generativelanguage.googleapis.com"));
        Assert.False(GeminiRestAssistanceProvider.IsAllowedEndpoint("https://attacker.invalid"));
        Assert.False(GeminiRestAssistanceProvider.IsAllowedEndpoint("https://generativelanguage.googleapis.com@attacker.invalid"));
        Assert.True(GeminiRestAssistanceProvider.IsAllowedEndpoint("https://generativelanguage.googleapis.com/v1beta"));
    }

    [Fact]
    public async Task GatedLiveSyntheticOnlySmoke()
    {
        var key = Environment.GetEnvironmentVariable("GEMINI_API_KEY");
        var model = Environment.GetEnvironmentVariable("GEMINI_MODEL");
        var enabled = Environment.GetEnvironmentVariable("ASSISTANCE_ENABLE_LIVE_GEMINI");
        var smoke = Environment.GetEnvironmentVariable("RUN_LIVE_GEMINI_SMOKE");
        if (!string.Equals(smoke, "true", StringComparison.OrdinalIgnoreCase)
            || !string.Equals(enabled, "true", StringComparison.OrdinalIgnoreCase)
            || string.IsNullOrWhiteSpace(key)
            || string.IsNullOrWhiteSpace(model))
        {
            output.WriteLine("SKIPPED live Gemini smoke: explicit opt-in, enable flag, key, and model are all required.");
            return;
        }

        var endpointBase = Environment.GetEnvironmentVariable("GEMINI_ENDPOINT_BASE");
        Assert.True(GeminiRestAssistanceProvider.IsAllowedEndpoint(endpointBase));
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["GEMINI_API_KEY"] = key })
            .Build();
        using var client = new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false })
        {
            Timeout = Timeout.InfiniteTimeSpan
        };
        var provider = new GeminiRestAssistanceProvider(
            client,
            configuration,
            Options.Create(new AssistanceOptions
            {
                Provider = "gemini",
                GeminiModel = model,
                GeminiEndpointBase = endpointBase,
                EnableLiveGemini = true
            }));

        var total = Stopwatch.StartNew();
        var english = await provider.ProposeClericalWordingAsync(
            ClericalRequest("Synthetic review reference 12.", "en"), CancellationToken.None);
        var malayalam = await provider.ProposeClericalWordingAsync(
            ClericalRequest("സിന്തറ്റിക് പരിശോധനാ റഫറൻസ് 12.", "ml"), CancellationToken.None);
        var literal = await provider.CaptureLiteralFieldsAsync(
            LiteralRequest("Synthetic literal reference 12.", "en"), CancellationToken.None);
        total.Stop();

        Assert.Equal(1, english.SchemaVersion);
        Assert.Equal(1, malayalam.SchemaVersion);
        Assert.Equal(1, literal.SchemaVersion);
        Assert.DoesNotContain(key, JsonSerializer.Serialize(english, WebJson), StringComparison.Ordinal);
        Assert.DoesNotContain(key, JsonSerializer.Serialize(malayalam, WebJson), StringComparison.Ordinal);
        Assert.DoesNotContain(key, JsonSerializer.Serialize(literal, WebJson), StringComparison.Ordinal);
        output.WriteLine($"Opt-in live Gemini smoke latency: {total.ElapsedMilliseconds} ms; abstentions: {english.AbstentionCount + malayalam.AbstentionCount + literal.AbstentionCount}.");
    }

    private static GeminiRestAssistanceProvider CreateProvider(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler,
        int timeoutSeconds = 15)
    {
        var options = Options.Create(new AssistanceOptions
        {
            Provider = "gemini",
            GeminiModel = TestModel,
            GeminiTimeoutSeconds = timeoutSeconds,
            EnableLiveGemini = true
        });
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["GEMINI_API_KEY"] = TestApiKey })
            .Build();
        return new GeminiRestAssistanceProvider(new HttpClient(new FakeHandler(handler)), configuration, options);
    }

    private static ClericalWordingProviderRequest ClericalRequest(string source, string locale)
        => new(new AssistanceProviderContext(TestModel, locale, 4000, 6000), source,
            [new AssistanceSourceField("Findings", source, 0, source.EnumerateRunes().Count())]);

    private static LiteralCaptureProviderRequest LiteralRequest(string source, string locale)
        => new(new AssistanceProviderContext(TestModel, locale, 4000, 6000), source,
            [new AssistanceSourceField("Findings", source, 0, source.EnumerateRunes().Count())]);

    private static string ClericalOutput(string proposal, string source)
    {
        var codePoints = source.EnumerateRunes().Count();
        return JsonSerializer.Serialize(new
        {
            schemaVersion = 1,
            proposedFields = new Dictionary<string, string> { ["Findings"] = proposal },
            citations = new[]
            {
                new { fieldKey = "Findings", startCodePoint = 0, endCodePoint = codePoints, isAmbiguous = false }
            },
            unsupportedClaimFlags = Array.Empty<string>(),
            abstentionCount = 0
        }, WebJson);
    }

    private static string Envelope(string output)
        => JsonSerializer.Serialize(new
        {
            candidates = new[]
            {
                new { finishReason = "STOP", content = new { parts = new[] { new { text = output } } } }
            }
        }, WebJson);

    private static string Envelope(object output)
        => Envelope(JsonSerializer.Serialize(output, WebJson));

    private static HttpResponseMessage JsonResponse(string body)
        => new(HttpStatusCode.OK)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        };

    private sealed class FakeHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
            => send(request, cancellationToken);
    }
}
