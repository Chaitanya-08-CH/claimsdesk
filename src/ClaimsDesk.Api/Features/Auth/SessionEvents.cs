using System.Globalization;
using System.Security.Claims;
using ClaimsDesk.Api.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;

namespace ClaimsDesk.Api.Features.Auth;

/// <summary>
/// Checks the account on every request, so a deactivation, new password or new role takes
/// effect at once. Refuses sessions that were signed out, and ends a session 8 hours after sign-in, however busy it was.
/// </summary>
public sealed class SessionEvents(AppDbContext db, TimeProvider clock) : CookieAuthenticationEvents
{
    public static readonly TimeSpan IdleLimit = TimeSpan.FromMinutes(30);
    public static readonly TimeSpan AbsoluteLimit = TimeSpan.FromHours(8);

    private const string StartedKey = "started";
    private const string StampClaim = "stamp";
    private const string SessionClaim = "session";

    // Renewing at most once a minute keeps "30 minutes from last use" true to the minute.
    private static readonly TimeSpan RenewAfter = TimeSpan.FromMinutes(1);

    public static AuthenticationProperties NewSession(DateTimeOffset started) =>
        new() { Items = { [StartedKey] = started.ToString("O", CultureInfo.InvariantCulture) } };

    public static DateTimeOffset? StartedAt(AuthenticationProperties? properties) =>
        properties?.Items.TryGetValue(StartedKey, out var text) == true
        && DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, out var started)
            ? started
            : null;

    public static ClaimsPrincipal CreatePrincipal(
        Guid userId, string role, string securityStamp, Guid sessionId) =>
        new(new ClaimsIdentity(
            [
                new Claim(ClaimTypes.NameIdentifier, userId.ToString()),
                new Claim(ClaimTypes.Role, role),
                new Claim(StampClaim, securityStamp),
                new Claim(SessionClaim, sessionId.ToString()),
            ],
            CookieAuthenticationDefaults.AuthenticationScheme));

    public static Guid? SessionId(ClaimsPrincipal? principal) =>
        Guid.TryParse(principal?.FindFirstValue(SessionClaim), out var id) ? id : null;

    public override async Task ValidatePrincipal(CookieValidatePrincipalContext context)
    {
        var now = clock.GetUtcNow();
        var started = StartedAt(context.Properties);
        if (started is null || now - started >= AbsoluteLimit
            || SessionId(context.Principal) is not { } sessionId
            || !Guid.TryParse(context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
        {
            context.RejectPrincipal();
            return;
        }

        var account = await (
            from user in db.Users
            join link in db.UserRoles on user.Id equals link.UserId
            join role in db.Roles on link.RoleId equals role.Id
            where user.Id == userId && !db.EndedSessions.Any(s => s.Id == sessionId)
            select new { user.IsActive, user.SecurityStamp, Role = role.Name })
            .SingleOrDefaultAsync(context.HttpContext.RequestAborted);

        if (account is not { IsActive: true, SecurityStamp: { } stamp, Role: { } roleName }
            || stamp != context.Principal.FindFirstValue(StampClaim))
        {
            context.RejectPrincipal();
            return;
        }

        context.ReplacePrincipal(CreatePrincipal(userId, roleName, stamp, sessionId));
        context.ShouldRenew = now - context.Properties.IssuedUtc >= RenewAfter;
    }

    public override Task RedirectToLogin(RedirectContext<CookieAuthenticationOptions> context)
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        return Task.CompletedTask;
    }

    public override Task RedirectToAccessDenied(RedirectContext<CookieAuthenticationOptions> context)
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return Task.CompletedTask;
    }
}
