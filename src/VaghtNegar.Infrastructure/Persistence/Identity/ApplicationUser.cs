using Microsoft.AspNetCore.Identity;

namespace VaghtNegar.Infrastructure.Persistence.Identity;

/// <summary>
/// Local VaghtNegar account. Existing Keycloak subject IDs remain on Patient/Doctor
/// during the transition and are not overwritten by this account identifier.
/// </summary>
public sealed class ApplicationUser : IdentityUser<Guid>
{
    public string DisplayName { get; set; } = string.Empty;
    public string? MobileNumber { get; set; }
    public bool IsMobileVerified { get; set; }
    public bool MustChangePassword { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public bool IsActive { get; set; } = true;
}
