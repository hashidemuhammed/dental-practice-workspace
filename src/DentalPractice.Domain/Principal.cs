using Microsoft.AspNetCore.Identity;

namespace DentalPractice.Domain;

public sealed class Principal : IdentityUser<Guid>
{
    public string DisplayName { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAtUtc { get; set; }
}
