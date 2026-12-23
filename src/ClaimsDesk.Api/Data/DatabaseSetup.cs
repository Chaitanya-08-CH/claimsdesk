using ClaimsDesk.Api.Infrastructure;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace ClaimsDesk.Api.Data;

/// <summary>Schema migrations and permissions. Runs with the owner account, never inside the web app.</summary>
public static class DatabaseSetup
{
    public const string AppAccount = "claimsdesk_app";

    /// <summary>
    /// What the web app may do. It can't change the schema, delete business data, or touch
    /// notes and events once written.
    /// </summary>
    private const string GrantSql =
        $"""
        REVOKE ALL ON ALL TABLES IN SCHEMA public FROM {AppAccount};
        GRANT USAGE ON SCHEMA public TO {AppAccount};
        GRANT USAGE ON ALL SEQUENCES IN SCHEMA public TO {AppAccount};
        GRANT SELECT ON policyholders, policies TO {AppAccount};
        GRANT SELECT ON roles, role_claims, user_claims, user_logins, user_tokens TO {AppAccount};
        GRANT SELECT, INSERT ON claim_notes, claim_events TO {AppAccount};
        GRANT SELECT, INSERT, UPDATE ON users, claims, payments TO {AppAccount};
        GRANT SELECT, INSERT, DELETE ON user_roles, ended_sessions TO {AppAccount};
        """;

    public static async Task MigrateAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.MigrateAsync(cancellationToken);
        await db.Database.ExecuteSqlRawAsync(GrantSql, cancellationToken);

        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
        foreach (var name in Roles.All)
        {
            if (!await roles.RoleExistsAsync(name))
            {
                await roles.CreateAsync(new IdentityRole<Guid>(name) { Id = Guid.CreateVersion7() });
            }
        }
    }
}
