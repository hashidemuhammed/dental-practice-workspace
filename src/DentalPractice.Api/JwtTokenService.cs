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
    public const string SyntheticFallbackSigningKey = "DentalPractice-SyntheticOnly-DevSigningKey-2026-32BytesMin!";

    public string Issuer { get; set; } = DefaultIssuer;
    public string Audience { get; set; } = DefaultAudience;
    public string SigningKey { get; set; } = string.Empty;
    public int LifetimeMinutes { get; set; } = 15;

    public SymmetricSecurityKey ResolveSecurityKey(string dentalMode)
    {
        var keyMaterial = !string.IsNullOrWhiteSpace(SigningKey)
            ? SigningKey
            : Environment.GetEnvironmentVariable("JWT_SIGNING_KEY");

        if (string.IsNullOrWhiteSpace(keyMaterial))
        {
            if (!string.Equals(dentalMode, "synthetic-only", StringComparison.Ordinal))
                throw new InvalidOperationException("JWT signing key must be configured outside synthetic-only mode.");

            keyMaterial = SyntheticFallbackSigningKey;
        }

        var keyBytes = Encoding.UTF8.GetBytes(keyMaterial);
        if (keyBytes.Length < 32)
            throw new InvalidOperationException("JWT signing key must be at least 32 bytes for HS256.");

        return new SymmetricSecurityKey(keyBytes);
    }
}

public sealed class JwtTokenService(JwtOptions options, string dentalMode) : ITokenService
{
    private readonly SymmetricSecurityKey _signingKey = options.ResolveSecurityKey(dentalMode);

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
