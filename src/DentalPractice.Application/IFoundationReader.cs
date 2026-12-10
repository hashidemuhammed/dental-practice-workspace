using DentalPractice.Domain;

namespace DentalPractice.Application;

public interface IFoundationReader
{
    Task<FoundationStatus> ReadAsync(CancellationToken cancellationToken);
}
