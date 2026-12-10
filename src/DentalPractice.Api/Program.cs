using DentalPractice.Application;
using DentalPractice.Infrastructure;

var builder = WebApplication.CreateBuilder(args);
var mode = builder.Configuration["DentalMode"] ?? "synthetic-only";
if (!string.Equals(mode, "synthetic-only", StringComparison.Ordinal))
{
    Console.Error.WriteLine("P00 supports synthetic-only data.");
    Environment.ExitCode = 78;
    return;
}

var connection = builder.Configuration.GetConnectionString("Clinic");
var missingDatabase = string.IsNullOrWhiteSpace(connection);
builder.Services.AddSingleton<IFoundationReader>(_ => new SqlFoundationReader(connection ?? ""));

var app = builder.Build();
app.Use(async (context, next) =>
{
    context.Response.Headers.CacheControl = "no-store";
    context.Response.Headers["X-Correlation-ID"] = context.TraceIdentifier;
    await next(context);
});
app.MapGet("/health/live", () => Results.Ok(new { status = "alive", mode }));
app.MapGet("/health/ready", ReadFoundation);
app.MapGet("/api/v1/foundation/summary", ReadFoundation);
app.Run();

async Task<IResult> ReadFoundation(IFoundationReader reader, CancellationToken cancellationToken)
{
    if (missingDatabase)
        return Results.Json(new { status = "unavailable", mode }, statusCode: 503);

    var status = await reader.ReadAsync(cancellationToken);
    return status.Status == "ready"
        ? Results.Ok(status)
        : Results.Json(new { status = "unavailable", mode }, statusCode: 503);
}
