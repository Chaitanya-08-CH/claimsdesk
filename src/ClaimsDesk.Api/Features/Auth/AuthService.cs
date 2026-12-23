using ClaimsDesk.Api.Data;
using ClaimsDesk.Api.Infrastructure;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace ClaimsDesk.Api.Features.Auth;

public sealed record LoginRequest(string? Email, string? Password);

public sealed record ChangePasswordRequest(string? CurrentPassword, string? NewPassword);

public sealed record CsrfResponse(string Token);

public sealed record MeResponse(Guid Id, string Email, string DisplayName, string Role, decimal PaymentLimit);

public sealed class AuthService(
    AppDbContext db,
    UserManager<AppUser> users,
    SignInManager<AppUser> signIn,
    IPasswordHasher<AppUser> hasher,
    TimeProvider clock)
{
    private static readonly AppUser Nobody = new() { DisplayName = "" };
    private static readonly string NobodyHash = new PasswordHasher<AppUser>().HashPassword(Nobody, "no such account");

    /// <summary>Returns null for every kind of failure, so a caller can't tell which accounts exist.</summary>
    public async Task<MeResponse?> SignInAsync(HttpContext http, LoginRequest request, CancellationToken cancellationToken)
    {
        var password = request.Password ?? "";
        var email = request.Email?.Trim() ?? "";
        if (password.Length > PasswordRules.MaxLength || email.Length > 254)
        {
            return null;
        }

        var user = await users.FindByEmailAsync(email);
        if (user is null || !user.IsActive || await users.IsLockedOutAsync(user))
        {
            // Spend the same time as a real check, so response times don't reveal accounts either.
            hasher.VerifyHashedPassword(Nobody, NobodyHash, password);
            return null;
        }

        var check = await signIn.CheckPasswordSignInAsync(user, password, lockoutOnFailure: true);
        if (!check.Succeeded)
        {
            return null;
        }

        var me = await GetMeAsync(user.Id, cancellationToken);
        await StartSessionAsync(http, user, me.Role, clock.GetUtcNow(), Guid.CreateVersion7());
        return me;
    }

    /// <summary>Ends this session on the server too, so a copy of its cookie stops working.</summary>
    public async Task SignOutAsync(HttpContext http, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        if (SessionEvents.SessionId(http.User) is { } id)
        {
            await db.EndedSessions.Where(s => s.ExpiresAt < now).ExecuteDeleteAsync(cancellationToken);
            // Two sign-outs at the same moment are fine. The values are sent as parameters.
            await db.Database.ExecuteSqlAsync(
                $"""
                INSERT INTO ended_sessions (id, expires_at)
                VALUES ({id}, {now + SessionEvents.AbsoluteLimit}) ON CONFLICT DO NOTHING
                """,
                cancellationToken);
        }

        await http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    }

    public async Task<MeResponse> GetMeAsync(Guid userId, CancellationToken cancellationToken) =>
        await (
            from user in db.Users
            join link in db.UserRoles on user.Id equals link.UserId
            join role in db.Roles on link.RoleId equals role.Id
            where user.Id == userId
            select new MeResponse(user.Id, user.Email!, user.DisplayName, role.Name!, user.PaymentLimit))
            .SingleAsync(cancellationToken);

    /// <summary>Signs out the person's other devices and keeps this one signed in.</summary>
    public async Task<Result<bool>> ChangePasswordAsync(
        HttpContext http, CurrentUser current, ChangePasswordRequest request)
    {
        var validator = new Validator();
        var newPassword = PasswordRules.Check(validator, "newPassword", request.NewPassword);
        var currentPassword = request.CurrentPassword ?? "";
        if (currentPassword.Length is 0 or > PasswordRules.MaxLength)
        {
            validator.Add("currentPassword", "Enter your current password.");
        }
        else if (currentPassword == newPassword)
        {
            validator.Add("newPassword", "Choose a password you are not using now.");
        }

        if (validator.Failure is { } invalid)
        {
            return invalid;
        }

        var user = (await users.FindByIdAsync(current.Id.ToString()))!;

        // Wrong guesses count towards the lockout here too.
        var check = await signIn.CheckPasswordSignInAsync(user, currentPassword, lockoutOnFailure: true);
        if (!check.Succeeded)
        {
            return new Failure.Invalid(
                "currentPassword",
                check.IsLockedOut
                    ? "Too many wrong passwords. Try again in 15 minutes."
                    : "This is not your current password.");
        }

        (await users.ChangePasswordAsync(user, currentPassword, newPassword)).ThrowIfFailed();
        var session = await http.AuthenticateAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        await StartSessionAsync(
            http, user, current.Role,
            SessionEvents.StartedAt(session.Properties) ?? clock.GetUtcNow(),
            SessionEvents.SessionId(http.User) ?? Guid.CreateVersion7());
        return true;
    }

    private static Task StartSessionAsync(
        HttpContext http, AppUser user, string role, DateTimeOffset started, Guid sessionId) =>
        http.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            SessionEvents.CreatePrincipal(user.Id, role, user.SecurityStamp!, sessionId),
            SessionEvents.NewSession(started));
}

public static class IdentityResultExtensions
{
    /// <summary>For steps whose input was already checked, where a failure is a defect.</summary>
    public static void ThrowIfFailed(this IdentityResult result)
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(
                "Identity refused the change: " + string.Join(", ", result.Errors.Select(e => e.Code)));
        }
    }
}
