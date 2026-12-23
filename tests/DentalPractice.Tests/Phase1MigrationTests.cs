using DentalPractice.Application;
using DentalPractice.Domain;
using DentalPractice.Infrastructure;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace DentalPractice.Tests;

public sealed class Phase1MigrationTests
{
    [Fact]
    public async Task P01_I01_ApplyMigrations_OnCleanDatabase_ReconcilesFoundationAndHistoryIdempotently()
    {
        var dbName = $"DentalClean_{Guid.NewGuid():N}";
        await SqlTestEnvironment.CreateEmptyDatabaseAsync(dbName);
        try
        {
            var connStr = SqlTestEnvironment.BuildDatabaseConnectionString(dbName);
            await using var provider = BuildServiceProvider(connStr);

            using (var scope = provider.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<DentalPracticeDbContext>();
                await db.Database.MigrateAsync();
                // Applying migrations twice must be a safe no-op.
                await db.Database.MigrateAsync();

                var seeder = scope.ServiceProvider.GetRequiredService<SyntheticSeeder>();
                await seeder.SeedAsync(CancellationToken.None);
                await seeder.SeedAsync(CancellationToken.None);

                var applied = (await db.Database.GetAppliedMigrationsAsync()).ToList();
                Assert.Equal(8, applied.Count);
                Assert.Contains(applied, m => m.Contains("InitialPhase1Schema", StringComparison.Ordinal));
                Assert.Contains(applied, m => m.Contains("AddPhase2SchedulingAndDiscovery", StringComparison.Ordinal));
                Assert.Contains(applied, m => m.Contains("HardenIdempotencyRecords", StringComparison.Ordinal));
                Assert.Contains(applied, m => m.Contains("AddPhase3ChartAndAllergyProvenance", StringComparison.Ordinal));
                Assert.Contains(applied, m => m.Contains("AddPhase4EncounterWorkflow", StringComparison.Ordinal));
                Assert.Contains(applied, m => m.Contains("AddPhase4EncounterAuthorForeignKeys", StringComparison.Ordinal));
                Assert.Contains(applied, m => m.Contains("AddPhase5ProtectedDocuments", StringComparison.Ordinal));
                Assert.Contains(applied, m => m.Contains("AddPhase6BoundedTextAssistance", StringComparison.Ordinal));

                var clinics = await db.Clinics.OrderBy(c => c.Id).ToListAsync();
                Assert.Equal(2, clinics.Count);
                Assert.Equal((1, "CLINIC-A", "Synthetic clinic A"), (clinics[0].Id, clinics[0].Code, clinics[0].Name));
                Assert.Equal((2, "CLINIC-B", "Synthetic clinic B"), (clinics[1].Id, clinics[1].Code, clinics[1].Name));
                Assert.NotEqual(0, clinics[0].Latitude);
                Assert.NotEqual(0, clinics[1].Latitude);
            }

            var foundation = await new SqlFoundationReader(connStr).ReadAsync(CancellationToken.None);
            Assert.Equal("ready", foundation.Status);
            Assert.Equal(1, foundation.SchemaVersion);
            Assert.Equal(2, foundation.SampleClinicCount);
        }
        finally
        {
            await SqlTestEnvironment.DropDatabaseIfExistsAsync(dbName);
        }
    }

    [Fact]
    public async Task P01_I01_ApplyMigrations_OnP00InitializedDatabase_ReconcilesClinicsWithoutDuplicateSeedErrors()
    {
        var dbName = $"DentalP00_{Guid.NewGuid():N}";
        await SqlTestEnvironment.CreateEmptyDatabaseAsync(dbName);
        try
        {
            var connStr = SqlTestEnvironment.BuildDatabaseConnectionString(dbName);

            // Simulate P00 sql/0001_foundation.sql execution on this database prior to EF migrations.
            await using (var sqlConn = new SqlConnection(connStr))
            {
                await sqlConn.OpenAsync();
                await using var cmd = sqlConn.CreateCommand();
                cmd.CommandText = """
                    SET XACT_ABORT ON;
                    BEGIN TRANSACTION;
                    IF OBJECT_ID(N'dbo.FoundationSchema', N'U') IS NULL
                        CREATE TABLE dbo.FoundationSchema (Version int NOT NULL PRIMARY KEY);
                    IF OBJECT_ID(N'dbo.FoundationClinic', N'U') IS NULL
                        CREATE TABLE dbo.FoundationClinic (Id int NOT NULL PRIMARY KEY, Label nvarchar(100) NOT NULL);
                    IF NOT EXISTS (SELECT 1 FROM dbo.FoundationSchema WHERE Version = 1)
                        INSERT INTO dbo.FoundationSchema (Version) VALUES (1);
                    IF NOT EXISTS (SELECT 1 FROM dbo.FoundationClinic WHERE Id = 1)
                        INSERT INTO dbo.FoundationClinic (Id, Label) VALUES (1, N'Synthetic clinic A');
                    IF NOT EXISTS (SELECT 1 FROM dbo.FoundationClinic WHERE Id = 2)
                        INSERT INTO dbo.FoundationClinic (Id, Label) VALUES (2, N'Synthetic clinic B');
                    COMMIT;
                    """;
                await cmd.ExecuteNonQueryAsync();
            }

            await using var provider = BuildServiceProvider(connStr);
            using (var scope = provider.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<DentalPracticeDbContext>();
                await db.Database.MigrateAsync();

                var seeder = scope.ServiceProvider.GetRequiredService<SyntheticSeeder>();
                await seeder.SeedAsync(CancellationToken.None);
                await seeder.SeedAsync(CancellationToken.None);

                var applied = (await db.Database.GetAppliedMigrationsAsync()).ToList();
                Assert.Equal(8, applied.Count);
                Assert.Contains(applied, m => m.Contains("InitialPhase1Schema", StringComparison.Ordinal));
                Assert.Contains(applied, m => m.Contains("AddPhase2SchedulingAndDiscovery", StringComparison.Ordinal));
                Assert.Contains(applied, m => m.Contains("HardenIdempotencyRecords", StringComparison.Ordinal));
                Assert.Contains(applied, m => m.Contains("AddPhase3ChartAndAllergyProvenance", StringComparison.Ordinal));
                Assert.Contains(applied, m => m.Contains("AddPhase4EncounterWorkflow", StringComparison.Ordinal));
                Assert.Contains(applied, m => m.Contains("AddPhase4EncounterAuthorForeignKeys", StringComparison.Ordinal));
                Assert.Contains(applied, m => m.Contains("AddPhase5ProtectedDocuments", StringComparison.Ordinal));
                Assert.Contains(applied, m => m.Contains("AddPhase6BoundedTextAssistance", StringComparison.Ordinal));

                var clinics = await db.Clinics.OrderBy(c => c.Id).ToListAsync();
                Assert.Equal(2, clinics.Count);
                Assert.Equal("Synthetic clinic A", clinics[0].Name);
                Assert.Equal("Synthetic clinic B", clinics[1].Name);
                Assert.NotEqual(0, clinics[0].Latitude);
                Assert.NotEqual(0, clinics[1].Latitude);
            }

            var foundation = await new SqlFoundationReader(connStr).ReadAsync(CancellationToken.None);
            Assert.Equal("ready", foundation.Status);
            Assert.Equal(1, foundation.SchemaVersion);
            Assert.Equal(2, foundation.SampleClinicCount);
        }
        finally
        {
            await SqlTestEnvironment.DropDatabaseIfExistsAsync(dbName);
        }
    }

    private static ServiceProvider BuildServiceProvider(string connectionString)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<DentalPracticeDbContext>(options => options.UseSqlServer(connectionString));
        services
            .AddIdentityCore<Principal>()
            .AddRoles<IdentityRole<Guid>>()
            .AddEntityFrameworkStores<DentalPracticeDbContext>();
        services.AddOptions<AssistanceOptions>();
        services.AddScoped<SyntheticSeeder>();
        return services.BuildServiceProvider();
    }
}
