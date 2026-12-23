using System.Security.Claims;

namespace ClaimsDesk.Api.Infrastructure;

/// <summary>Who is calling. The role is read from the database on every request.</summary>
public sealed record CurrentUser(Guid Id, string Role)
{
    public bool IsAdjuster => Role == Roles.Adjuster;
    public bool IsManager => Role == Roles.Manager;

    public static CurrentUser From(ClaimsPrincipal principal) => new(
        Guid.Parse(principal.FindFirstValue(ClaimTypes.NameIdentifier)!),
        principal.FindFirstValue(ClaimTypes.Role)!);
}
