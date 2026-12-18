using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using DentalPractice.Application;
using DentalPractice.Domain;
using Microsoft.IdentityModel.Tokens;

namespace DentalPractice.Api;

public sealed class JwtOptions
{
    public const string DefaultIssuer = "DentalPractice.Demo";
    public const string DefaultAudience = "DentalPractice.Workspace";

    public string Issuer { get; set; } = DefaultIssuer;
    public string Audience { get; set; } = DefaultAudience;
    public string SigningKey { get; set; } = string.Empty;
    public int LifetimeMinutes { get; set; } = 15;

    public SymmetricSecurityKey ResolveSecurityKey()
    {
        var keyMaterial = !string.IsNullOrWhiteSpace(SigningKey)
            ? SigningKey
            : Environment.GetEnvironmentVariable("JWT_SIGNING_KEY");

        if (string.IsNullOrWhiteSpace(keyMaterial))
        {
            throw new InvalidOperationException(
                "JWT signing key is not configured. Set Jwt:SigningKey or JWT_SIGNING_KEY (minimum 32 UTF-8 bytes).");
        }

        if (Encoding.UTF8.GetByteCount(keyMaterial) < 32)
        {
            throw new InvalidOperationException(
                "JWT signing key must be at least 32 UTF-8 bytes for HS256.");
        }

        var keyBytes = Encoding.UTF8.GetBytes(keyMaterial);
        return new SymmetricSecurityKey(keyBytes);
    }
}

public sealed class JwtTokenService(JwtOptions options) : ITokenService
{
    private readonly SymmetricSecurityKey _signingKey = options.ResolveSecurityKey();

    public TokenResult IssueToken(Principal principal)
    {
        var now = DateTimeOffset.UtcNow;
        var expiresAt = now.AddMinutes(options.LifetimeMinutes > 0 ? options.LifetimeMinutes : 15);

        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, principal.Id.ToString()),
            new Claim(JwtRegisteredClaimNames.UniqueName, principal.UserName ?? string.Empty),
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N"))
        };

        var credentials = new SigningCredentials(_signingKey, SecurityAlgorithms.HmacSha256);
        var token = new JwtSecurityToken(
            issuer: options.Issuer,
            audience: options.Audience,
            claims: claims,
            notBefore: now.UtcDateTime,
            expires: expiresAt.UtcDateTime,
            signingCredentials: credentials);

        var encoded = new JwtSecurityTokenHandler().WriteToken(token);
        return new TokenResult(encoded, expiresAt);
    }
}
