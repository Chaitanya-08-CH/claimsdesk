using ClaimsDesk.Api.Data;
using ClaimsDesk.Api.Domain;
using ClaimsDesk.Api.Features.Auth;
using ClaimsDesk.Api.Features.Claims;
using ClaimsDesk.Api.Infrastructure;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace ClaimsDesk.Api.Features.Users;

public sealed record CreateUserRequest(
    string? Email, string? DisplayName, string? Role, string? PaymentLimit, string? Password);

/// <summary>A field left out stays as it is.</summary>
public sealed record UpdateUserRequest
{
    public string? DisplayName { get; init; }
    public string? Role { get; init; }
    public string? PaymentLimit { get; init; }
    public bool? IsActive { get; init; }
    public string? Password { get; init; }
}

public sealed record UserView(
    Guid Id, string Email, string DisplayName, string Role, decimal PaymentLimit, bool IsActive);

public sealed class UserService(AppDbContext db, UserManager<AppUser> users)
{
    /// <summary>Any fixed number works. It makes user changes wait for each other.</summary>
    private const long UserChangesLock = 7_301_001;

    private static readonly RuleError LastAdmin =
        new("last_admin", "This is the last active admin. Make someone else an admin first.");

    public async Task<Result<PagedResponse<UserView>>> ListAsync(
        int? page, int? pageSize, CancellationToken cancellationToken)
    {
        var validator = new Validator();
        var paging = PageRequest.Read(validator, page, pageSize);
        return validator.Failure is { } invalid
            ? invalid
            : await paging.ToPageAsync(
                from user in db.Users.AsNoTracking()
                join link in db.UserRoles on user.Id equals link.UserId
                join role in db.Roles on link.RoleId equals role.Id
                orderby user.DisplayName, user.Id
                select new UserView(
                    user.Id, user.Email!, user.DisplayName, role.Name!, user.PaymentLimit, user.IsActive),
                cancellationToken);
    }

    public async Task<IReadOnlyList<Person>> ListAdjustersAsync(CancellationToken cancellationToken) =>
        await db.ActiveAdjusters().AsNoTracking()
            .OrderBy(u => u.DisplayName).ThenBy(u => u.Id)
            .Select(u => new Person(u.Id, u.DisplayName, u.IsActive))
            .ToListAsync(cancellationToken);

    public async Task<Result<UserView>> CreateAsync(CreateUserRequest request, CancellationToken cancellationToken)
    {
        var validator = new Validator();
        var email = validator.Text("email", request.Email, 3, 254);
        if (!new System.ComponentModel.DataAnnotations.EmailAddressAttribute().IsValid(email) || email.Any(char.IsWhiteSpace))
        {
            validator.Add("email", "Enter an email address, such as name@example.com.");
        }

        var name = validator.Text("displayName", request.DisplayName, 1, 100);
        var role = CheckRole(validator, request.Role);
        var limit = request.PaymentLimit is null
            ? 0
            : validator.Money("paymentLimit", request.PaymentLimit, allowZero: true);
        CheckLimitFitsRole(validator, role, limit);
        var password = PasswordRules.Check(validator, "password", request.Password);
        if (validator.Failure is { } invalid)
        {
            return invalid;
        }

        await using var transaction = await BeginUserChangeAsync(cancellationToken);
        if (await users.FindByEmailAsync(email) is not null)
        {
            return new Failure.Invalid("email", "Someone already uses this email address.");
        }

        var user = new AppUser
        {
            Id = Guid.CreateVersion7(),
            UserName = email,
            Email = email,
            DisplayName = name,
            PaymentLimit = limit,
        };
        (await users.CreateAsync(user, password)).ThrowIfFailed();
        (await users.AddToRoleAsync(user, role)).ThrowIfFailed();
        await transaction.CommitAsync(cancellationToken);
        return ToView(user, role);
    }

    public async Task<Result<UserView>> UpdateAsync(
        Guid id, UpdateUserRequest request, CancellationToken cancellationToken)
    {
        var validator = new Validator();
        var name = request.DisplayName is null
            ? null
            : validator.Text("displayName", request.DisplayName, 1, 100);
        var newRole = request.Role is null ? null : CheckRole(validator, request.Role);
        decimal? limit = request.PaymentLimit is null
            ? null
            : validator.Money("paymentLimit", request.PaymentLimit, allowZero: true);
        var password = request.Password is null
            ? null
            : PasswordRules.Check(validator, "password", request.Password);

        await using var transaction = await BeginUserChangeAsync(cancellationToken);
        var user = await db.Users.SingleOrDefaultAsync(u => u.Id == id, cancellationToken);
        if (user is null)
        {
            return Failure.Missing;
        }

        var oldRole = (await users.GetRolesAsync(user)).Single();
        var role = newRole ?? oldRole;
        var isActive = request.IsActive ?? user.IsActive;
        CheckLimitFitsRole(validator, role, limit ?? 0);
        if (validator.Failure is { } invalid)
        {
            return invalid;
        }

        var losesAdmin = oldRole == Roles.Admin && user.IsActive && !(role == Roles.Admin && isActive);
        if (losesAdmin && await db.InRole(Roles.Admin).CountAsync(u => u.IsActive, cancellationToken) == 1)
        {
            return LastAdmin;
        }

        user.DisplayName = name ?? user.DisplayName;
        user.PaymentLimit = role == Roles.Adjuster ? limit ?? user.PaymentLimit : 0;
        var endSessions = user.IsActive && !isActive;
        user.IsActive = isActive;
        if (role != oldRole)
        {
            (await users.RemoveFromRoleAsync(user, oldRole)).ThrowIfFailed();
            (await users.AddToRoleAsync(user, role)).ThrowIfFailed();
        }

        if (password is not null)
        {
            user.PasswordHash = users.PasswordHasher.HashPassword(user, password);
            user.AccessFailedCount = 0;
            user.LockoutEnd = null;
            endSessions = true;
        }

        // A new stamp signs the person out everywhere.
        (endSessions ? await users.UpdateSecurityStampAsync(user) : await users.UpdateAsync(user)).ThrowIfFailed();
        await transaction.CommitAsync(cancellationToken);
        return ToView(user, role);
    }

    private static string CheckRole(Validator validator, string? role)
    {
        if (role is null || !Roles.All.Contains(role))
        {
            validator.Add("role", $"Use one of: {string.Join(", ", Roles.All)}.");
        }

        return role ?? "";
    }

    private static void CheckLimitFitsRole(Validator validator, string role, decimal limit)
    {
        if (limit > 0 && role != Roles.Adjuster)
        {
            validator.Add("paymentLimit", "Only adjusters have a payment limit.");
        }
    }

    private static UserView ToView(AppUser user, string role) =>
        new(user.Id, user.Email!, user.DisplayName, role, user.PaymentLimit, user.IsActive);

    /// <summary>One user change at a time, so two admins can't remove each other at the same moment.</summary>
    private async Task<Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction> BeginUserChangeAsync(
        CancellationToken cancellationToken)
    {
        var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({UserChangesLock})", cancellationToken);
        return transaction;
    }
}
