using System.Net;
using System.Threading.RateLimiting;
using DentalPractice.Api;
using DentalPractice.Api.Endpoints;
using DentalPractice.Api.HostedServices;
using DentalPractice.Application;
using DentalPractice.Domain;
using DentalPractice.Infrastructure;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);
var mode = builder.Configuration["DentalMode"] ?? "synthetic-only";
if (!string.Equals(mode, "synthetic-only", StringComparison.Ordinal))
{
    Console.Error.WriteLine("P01 supports synthetic-only data.");
    Environment.ExitCode = 78;
    return;
}

builder.Services.AddSingleton<IFoundationReader>(sp =>
{
    var conn = sp.GetRequiredService<IConfiguration>().GetConnectionString("Clinic");
    return new SqlFoundationReader(conn ?? "");
});

builder.Services.AddDbContext<DentalPracticeDbContext>((sp, options) =>
{
    var conn = sp.GetRequiredService<IConfiguration>().GetConnectionString("Clinic");
    options.UseSqlServer(string.IsNullOrWhiteSpace(conn)
        ? "Server=localhost;Database=DentalPracticeDemo;Trusted_Connection=False;"
        : conn);
});

builder.Services
    .AddIdentityCore<Principal>(options =>
    {
        options.User.RequireUniqueEmail = false;
        options.Password.RequireDigit = true;
        options.Password.RequireLowercase = true;
        options.Password.RequireUppercase = true;
        options.Password.RequireNonAlphanumeric = true;
        options.Password.RequiredLength = 8;
        options.Lockout.AllowedForNewUsers = true;
        options.Lockout.MaxFailedAccessAttempts = 10;
        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
    })
    .AddRoles<IdentityRole<Guid>>()
    .AddEntityFrameworkStores<DentalPracticeDbContext>()
    .AddSignInManager()
    .AddDefaultTokenProviders();

var jwtOptions = new JwtOptions();
builder.Configuration.GetSection("Jwt").Bind(jwtOptions);
if (string.IsNullOrWhiteSpace(jwtOptions.Issuer))
    jwtOptions.Issuer = JwtOptions.DefaultIssuer;
if (string.IsNullOrWhiteSpace(jwtOptions.Audience))
    jwtOptions.Audience = JwtOptions.DefaultAudience;

var signingKey = jwtOptions.ResolveSecurityKey();
builder.Services.AddSingleton(jwtOptions);
builder.Services.AddSingleton<ITokenService>(_ => new JwtTokenService(jwtOptions));

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwtOptions.Issuer,
            ValidateAudience = true,
            ValidAudience = jwtOptions.Audience,
            ValidateLifetime = true,
            ClockSkew = TimeSpan.Zero,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = signingKey,
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256]
        };
        options.Events = new JwtBearerEvents
        {
            OnChallenge = async context =>
            {
                context.HandleResponse();
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                context.Response.ContentType = "application/json";
                await context.Response.WriteAsJsonAsync(new { error = "unauthorized" });
            }
        };
    });

builder.Services.AddAuthorization();
builder.Services.AddOptions<AssistanceOptions>()
    .Configure(options =>
    {
        options.Provider = builder.Configuration["ASSISTANCE_PROVIDER"] ?? "fixture";
        options.GeminiModel = builder.Configuration["GEMINI_MODEL"];
        options.GeminiEndpointBase = builder.Configuration["GEMINI_ENDPOINT_BASE"];
        options.GeminiTimeoutSeconds = builder.Configuration.GetValue("GEMINI_TIMEOUT_SECONDS", 15);
        options.EnableLiveGemini = builder.Configuration.GetValue("ASSISTANCE_ENABLE_LIVE_GEMINI", false);
    })
    .Validate(options => options.Provider is "fixture" or "gemini", "ASSISTANCE_PROVIDER must be fixture or gemini.")
    .Validate(options => options.GeminiTimeoutSeconds is >= 5 and <= 30, "GEMINI_TIMEOUT_SECONDS must be between 5 and 30.")
    .Validate(options => GeminiRestAssistanceProvider.IsAllowedEndpoint(options.GeminiEndpointBase),
        "GEMINI_ENDPOINT_BASE must use the approved Google Gemini HTTPS host.")
    .ValidateOnStart();

builder.Services.AddHttpClient<GeminiRestAssistanceProvider>("GeminiRest", client =>
{
    client.Timeout = Timeout.InfiniteTimeSpan;
})
.ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
{
    AllowAutoRedirect = false,
    AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
});

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.OnRejected = async (context, cancellationToken) =>
    {
        context.HttpContext.Response.ContentType = "application/json";
        await context.HttpContext.Response.WriteAsJsonAsync(new { error = "too_many_requests" }, cancellationToken);
    };

    options.AddPolicy("AuthRateLimit", httpContext =>
    {
        var config = httpContext.RequestServices.GetRequiredService<IConfiguration>();
        var permitLimit = Math.Max(1, config.GetValue("AuthRateLimiting:PermitLimit", 60));
        var windowSeconds = Math.Max(1, config.GetValue("AuthRateLimiting:WindowSeconds", 60));

        return RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "local",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = permitLimit,
                Window = TimeSpan.FromSeconds(windowSeconds),
                QueueLimit = 0
            });
    });
});

builder.Services.AddScoped<IAuditWriter, SqlAuditWriter>();
builder.Services.AddScoped<IScopeAuthorizationService, SqlScopeAuthorizationService>();
builder.Services.AddScoped<ISchedulingService, SqlSchedulingService>();
builder.Services.AddScoped<IClinicalChartService, SqlClinicalChartService>();
builder.Services.AddScoped<IEncounterWorkflowService, SqlEncounterWorkflowService>();
builder.Services.AddScoped<IProtectedDocumentService, SqlProtectedDocumentService>();
builder.Services.AddScoped<IAssistanceService, SqlAssistanceService>();
builder.Services.AddSingleton<DeterministicFixtureAssistanceProvider>();
builder.Services.AddSingleton<IAssistanceProvider>(sp =>
    sp.GetRequiredService<DeterministicFixtureAssistanceProvider>());
builder.Services.AddScoped<IAssistanceProviderResolver, AssistanceProviderResolver>();
builder.Services.AddSingleton<IPrivateDocumentStorage, FilePrivateDocumentStorage>();
builder.Services.AddSingleton<IPdfRenderer, QuestPdfRenderer>();
if (!string.IsNullOrWhiteSpace(builder.Configuration.GetConnectionString("Clinic")))
    builder.Services.AddHostedService<DocumentRenderWorker>();
builder.Services.AddScoped<SyntheticSeeder>();

var app = builder.Build();

app.Use(async (context, next) =>
{
    context.Response.Headers.CacheControl = "no-store";
    context.Response.Headers["X-Correlation-ID"] = context.TraceIdentifier;
    await next(context);
});

app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

var configuredConnection = app.Configuration.GetConnectionString("Clinic");
var hasDatabaseConnection = !string.IsNullOrWhiteSpace(configuredConnection);

if (hasDatabaseConnection && string.Equals(mode, "synthetic-only", StringComparison.Ordinal))
{
    using var scope = app.Services.CreateScope();
    var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("StartupMigration");
    try
    {
        var dbContext = scope.ServiceProvider.GetRequiredService<DentalPracticeDbContext>();
        await dbContext.Database.MigrateAsync();

        var seeder = scope.ServiceProvider.GetRequiredService<SyntheticSeeder>();
        await seeder.SeedAsync(CancellationToken.None);
    }
    catch (SqlException ex)
    {
        logger.LogWarning(ex, "Database unreachable during startup migration; ready endpoints will report unavailable.");
    }
}

app.MapGet("/health/live", () => Results.Ok(new { status = "alive", mode }));
app.MapGet("/health/ready", ReadFoundation);
app.MapGet("/api/v1/foundation/summary", ReadFoundation);

app.MapAuthEndpoints();
app.MapClinicEndpoints();
app.MapAuditEndpoints();
app.MapPublicDiscoveryEndpoints();
app.MapAppointmentEndpoints();
app.MapReceptionEndpoints();
app.MapClinicalChartEndpoints();
app.MapEncounterWorkflowEndpoints();
app.MapProtectedDocumentEndpoints();
app.MapAssistanceEndpoints();

app.Run();

async Task<IResult> ReadFoundation(IFoundationReader reader, IConfiguration configuration, CancellationToken cancellationToken)
{
    if (string.IsNullOrWhiteSpace(configuration.GetConnectionString("Clinic")))
        return Results.Json(new { status = "unavailable", mode }, statusCode: 503);

    var status = await reader.ReadAsync(cancellationToken);
    return status.Status == "ready"
        ? Results.Ok(status)
        : Results.Json(new { status = "unavailable", mode }, statusCode: 503);
}

public partial class Program;
