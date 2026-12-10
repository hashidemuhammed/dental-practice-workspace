using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace DentalPractice.Infrastructure;

public sealed class DentalPracticeDbContextFactory : IDesignTimeDbContextFactory<DentalPracticeDbContext>
{
    public DentalPracticeDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__Clinic")
            ?? "Server=localhost;Database=DentalPracticeDemo;User ID=sa;Password=DesignTimeOnly_NotUsed_2026!;Encrypt=True;TrustServerCertificate=True;";

        var optionsBuilder = new DbContextOptionsBuilder<DentalPracticeDbContext>();
        optionsBuilder.UseSqlServer(connectionString);
        return new DentalPracticeDbContext(optionsBuilder.Options);
    }
}
