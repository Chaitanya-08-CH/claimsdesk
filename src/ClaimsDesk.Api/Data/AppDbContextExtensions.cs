using ClaimsDesk.Api.Domain;
using ClaimsDesk.Api.Infrastructure;

namespace ClaimsDesk.Api.Data;

public static class AppDbContextExtensions
{
    public static void RecordEvent(
        this AppDbContext db, Guid claimId, Guid actorId, ClaimEventType type, ClaimEventData data, DateTimeOffset at) =>
        db.ClaimEvents.Add(new ClaimEvent
        {
            ClaimId = claimId,
            ActorId = actorId,
            Type = type,
            Data = data,
            CreatedAt = at,
        });

    public static IQueryable<AppUser> InRole(this AppDbContext db, string role) =>
        from user in db.Users
        join link in db.UserRoles on user.Id equals link.UserId
        join r in db.Roles on link.RoleId equals r.Id
        where r.Name == role
        select user;

    public static IQueryable<AppUser> ActiveAdjusters(this AppDbContext db) =>
        db.InRole(Roles.Adjuster).Where(u => u.IsActive);
}
