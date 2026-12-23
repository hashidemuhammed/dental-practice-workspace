using DentalPractice.Application;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace DentalPractice.Infrastructure;

public sealed class AssistanceProviderResolver(
    IOptions<AssistanceOptions> options,
    IConfiguration configuration,
    DeterministicFixtureAssistanceProvider fixtureProvider,
    GeminiRestAssistanceProvider geminiProvider) : IAssistanceProviderResolver
{
    public AssistanceProviderResolution Resolve(
        string profileProvider,
        string profileModel,
        string? endpointRef,
        string? secretRef,
        int profileTimeoutSeconds,
        bool profileEnabled)
    {
        var settings = options.Value;
        var configuredProvider = settings.Provider;
        var timeout = Math.Clamp(Math.Min(settings.GeminiTimeoutSeconds, profileTimeoutSeconds), 5, 30);
        if (!string.Equals(profileProvider, configuredProvider, StringComparison.Ordinal))
            return Disabled(string.IsNullOrWhiteSpace(profileModel) ? string.Empty : profileModel,
                timeout, "ProviderMismatch", "ProviderNotConfigured");
        if (!profileEnabled)
            return Disabled(profileModel, profileProvider == "gemini" ? timeout : Math.Clamp(profileTimeoutSeconds, 1, 120),
                "Disabled", "ProviderDisabled");
        if (profileProvider == "fixture")
            return new AssistanceProviderResolution(
                fixtureProvider, profileModel, Math.Clamp(profileTimeoutSeconds, 1, 120), "Configured", null);
        if (profileProvider != "gemini")
            return Disabled(string.Empty, timeout, "ProviderMismatch", "ProviderNotConfigured");
        if (!settings.EnableLiveGemini)
            return Disabled(settings.GeminiModel ?? string.Empty, timeout, "Disabled", "ProviderDisabled");
        if (string.IsNullOrWhiteSpace(settings.GeminiModel))
            return Disabled(string.Empty, timeout, "MissingModel", "ProviderNotConfigured");
        if (!string.Equals(profileModel, settings.GeminiModel, StringComparison.Ordinal))
            return Disabled(settings.GeminiModel, timeout, "ModelMismatch", "ProviderNotConfigured");
        if (settings.GeminiModel.Length > 128
            || !settings.GeminiModel.All(character => char.IsAsciiLetterOrDigit(character)
                || character is '-' or '_' or '.'))
            return Disabled(string.Empty, timeout, "InvalidModel", "ProviderNotConfigured");
        if (!string.Equals(secretRef, "GEMINI_API_KEY", StringComparison.Ordinal)
            || string.IsNullOrWhiteSpace(configuration["GEMINI_API_KEY"]))
            return Disabled(settings.GeminiModel, timeout, "MissingSecret", "ProviderNotConfigured");
        if (!string.IsNullOrWhiteSpace(settings.GeminiEndpointBase)
            && !string.Equals(endpointRef, "GEMINI_ENDPOINT_BASE", StringComparison.Ordinal))
            return Disabled(settings.GeminiModel, timeout, "EndpointReferenceMismatch", "ProviderNotConfigured");
        if (!GeminiRestAssistanceProvider.IsAllowedEndpoint(settings.GeminiEndpointBase))
            return Disabled(settings.GeminiModel, timeout, "InvalidEndpoint", "ProviderNotConfigured");

        return new AssistanceProviderResolution(
            geminiProvider, settings.GeminiModel, timeout, "Configured", null);
    }

    private static AssistanceProviderResolution Disabled(
        string model,
        int timeout,
        string configurationState,
        string reason)
        => new(null, model, timeout, configurationState, reason);
}
