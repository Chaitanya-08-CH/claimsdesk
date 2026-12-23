using Microsoft.AspNetCore.Authorization;

namespace ClaimsDesk.Api.Infrastructure;

public static class Roles
{
    public const string Adjuster = "Adjuster";
    public const string Manager = "Manager";
    public const string Admin = "Admin";

    public static readonly IReadOnlyList<string> All = [Adjuster, Manager, Admin];
}

/// <summary>Named policies. Every endpoint picks one; an endpoint without one is refused.</summary>
public static class Access
{
    public const string SignedIn = nameof(SignedIn);
    public const string ClaimsTeam = nameof(ClaimsTeam);
    public const string Adjuster = nameof(Adjuster);
    public const string Manager = nameof(Manager);
    public const string Admin = nameof(Admin);

    public static void Configure(AuthorizationOptions options)
    {
        options.AddPolicy(SignedIn, p => p.RequireAuthenticatedUser());
        options.AddPolicy(ClaimsTeam, p => p.RequireRole(Roles.Adjuster, Roles.Manager));
        options.AddPolicy(Adjuster, p => p.RequireRole(Roles.Adjuster));
        options.AddPolicy(Manager, p => p.RequireRole(Roles.Manager));
        options.AddPolicy(Admin, p => p.RequireRole(Roles.Admin));
        options.FallbackPolicy = new AuthorizationPolicyBuilder()
            .RequireAuthenticatedUser().RequireAssertion(_ => false).Build();
    }
}
