using System.Security.Cryptography;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace DentalPractice.Tests;

public sealed class DentalPracticeApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly string _databaseName = $"DentalTest_{Guid.NewGuid():N}";
    private string _connectionString = string.Empty;

    public string ConnectionString => _connectionString;
    public string SigningKey { get; } = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));

    public async Task InitializeAsync()
    {
        _connectionString = SqlTestEnvironment.BuildDatabaseConnectionString(_databaseName);
        await SqlTestEnvironment.CreateEmptyDatabaseAsync(_databaseName);
        _ = Services;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureLogging(logging =>
        {
            logging.ClearProviders();
            logging.AddConsole();
            logging.SetMinimumLevel(LogLevel.Warning);
        });
        builder.UseSetting("DentalMode", "synthetic-only");
        builder.UseSetting("ConnectionStrings:Clinic", _connectionString);
        builder.UseSetting("Jwt:SigningKey", SigningKey);
        builder.UseSetting("AuthRateLimiting:PermitLimit", "1000");
        builder.UseSetting("AuthRateLimiting:WindowSeconds", "60");

        builder.ConfigureAppConfiguration((_, configBuilder) =>
        {
            configBuilder.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["DentalMode"] = "synthetic-only",
                ["ConnectionStrings:Clinic"] = _connectionString,
                ["Jwt:SigningKey"] = SigningKey,
                ["AuthRateLimiting:PermitLimit"] = "1000",
                ["AuthRateLimiting:WindowSeconds"] = "60",
                ["ASSISTANCE_PROVIDER"] = "fixture",
                ["ASSISTANCE_ENABLE_LIVE_GEMINI"] = "false",
                ["GEMINI_API_KEY"] = "",
                ["GEMINI_MODEL"] = "",
                ["GEMINI_ENDPOINT_BASE"] = "",
                ["GEMINI_TIMEOUT_SECONDS"] = "15"
            });
        });
    }

    public new async Task DisposeAsync()
    {
        await base.DisposeAsync();
        await SqlTestEnvironment.DropDatabaseIfExistsAsync(_databaseName);
    }
}
