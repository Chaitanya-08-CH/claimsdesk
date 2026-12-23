using Microsoft.AspNetCore.Identity;

namespace ClaimsDesk.Api.Data;

public sealed class AppUser : IdentityUser<Guid>
{
    public required string DisplayName { get; set; }

    /// <summary>Largest payment an adjuster can approve alone. Always 0 for other roles.</summary>
    public decimal PaymentLimit { get; set; }

    public bool IsActive { get; set; } = true;
}
