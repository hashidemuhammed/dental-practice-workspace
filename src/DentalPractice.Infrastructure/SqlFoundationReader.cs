using DentalPractice.Application;
using DentalPractice.Domain;
using Microsoft.Data.SqlClient;

namespace DentalPractice.Infrastructure;

public sealed class SqlFoundationReader(string connectionString) : IFoundationReader
{
    public async Task<FoundationStatus> ReadAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var connection = new SqlConnection(connectionString);
            await connection.OpenAsync(cancellationToken);
            await using var command = connection.CreateCommand();
            command.CommandTimeout = 4;
            command.CommandText = """
                SELECT (SELECT COUNT(*) FROM dbo.FoundationSchema WHERE Version = 1),
                       (SELECT COUNT(*) FROM dbo.FoundationClinic);
                """;
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            if (await reader.ReadAsync(cancellationToken) && reader.GetInt32(0) == 1)
                return new("ready", "synthetic-only", 1, reader.GetInt32(1));
        }
        catch (SqlException)
        {
            // Keep database details out of the public health response.
        }

        return new("unavailable", "synthetic-only", 0, 0);
    }
}
