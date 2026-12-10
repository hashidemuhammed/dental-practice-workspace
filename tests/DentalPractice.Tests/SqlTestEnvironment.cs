using Microsoft.Data.SqlClient;

namespace DentalPractice.Tests;

internal static class SqlTestEnvironment
{
    public const string ConnectionEnvVar = "TEST_DB_CONNECTION";

    public static string GetBaseConnectionString()
    {
        var value = Environment.GetEnvironmentVariable(ConnectionEnvVar);
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidOperationException(
                $"Environment variable '{ConnectionEnvVar}' must be set to a real SQL Server connection string to run DentalPractice.Tests.");
        }

        return value;
    }

    public static string BuildDatabaseConnectionString(string databaseName)
    {
        var builder = new SqlConnectionStringBuilder(GetBaseConnectionString())
        {
            InitialCatalog = databaseName
        };
        return builder.ConnectionString;
    }

    public static async Task CreateEmptyDatabaseAsync(string databaseName, CancellationToken cancellationToken = default)
    {
        var masterBuilder = new SqlConnectionStringBuilder(GetBaseConnectionString())
        {
            InitialCatalog = "master"
        };

        await using var connection = new SqlConnection(masterBuilder.ConnectionString);
        await connection.OpenAsync(cancellationToken);

        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            IF DB_ID(N'{EscapeSqlIdentifier(databaseName)}') IS NOT NULL
            BEGIN
                ALTER DATABASE [{EscapeBracketIdentifier(databaseName)}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
                DROP DATABASE [{EscapeBracketIdentifier(databaseName)}];
            END
            CREATE DATABASE [{EscapeBracketIdentifier(databaseName)}];
            """;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public static async Task DropDatabaseIfExistsAsync(string databaseName, CancellationToken cancellationToken = default)
    {
        var masterBuilder = new SqlConnectionStringBuilder(GetBaseConnectionString())
        {
            InitialCatalog = "master"
        };

        await using var connection = new SqlConnection(masterBuilder.ConnectionString);
        await connection.OpenAsync(cancellationToken);

        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            IF DB_ID(N'{EscapeSqlIdentifier(databaseName)}') IS NOT NULL
            BEGIN
                ALTER DATABASE [{EscapeBracketIdentifier(databaseName)}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
                DROP DATABASE [{EscapeBracketIdentifier(databaseName)}];
            END
            """;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static string EscapeSqlIdentifier(string value) => value.Replace("'", "''", StringComparison.Ordinal);

    private static string EscapeBracketIdentifier(string value) => value.Replace("]", "]]", StringComparison.Ordinal);
}
