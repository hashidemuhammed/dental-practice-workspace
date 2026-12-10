using DentalPractice.Domain;

namespace DentalPractice.Application;

public sealed record TokenResult(string AccessToken, DateTimeOffset ExpiresAtUtc);

public interface ITokenService
{
    TokenResult IssueToken(Principal principal);
}
