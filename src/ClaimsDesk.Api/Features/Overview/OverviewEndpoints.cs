using ClaimsDesk.Api.Data;
using ClaimsDesk.Api.Domain;
using ClaimsDesk.Api.Features.Claims;
using ClaimsDesk.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace ClaimsDesk.Api.Features.Overview;

public sealed record StatusCount(ClaimStatus Status, int Count);

public sealed record OverviewResponse(
    int OpenClaims,
    int OpenOver30Days,
    int PaymentsWaiting,
    IReadOnlyList<StatusCount> OpenByStatus,
    IReadOnlyList<ClaimListItem> OldestOpen);

public sealed class OverviewService(AppDbContext db, ClaimQueries queries, TimeProvider clock)
{
    private static readonly ClaimStatus[] Open = [ClaimStatus.New, ClaimStatus.InReview];

    public async Task<OverviewResponse> GetAsync(CancellationToken cancellationToken)
    {
        var cutoff = clock.GetUtcNow().AddDays(-30);
        var open = db.Claims.AsNoTracking().Where(c => Open.Contains(c.Status));
        var counts = await open.GroupBy(c => c.Status)
            .Select(g => new { Status = g.Key, Count = g.Count(), Old = g.Count(c => c.RegisteredAt < cutoff) })
            .ToListAsync(cancellationToken);
        var waiting = await db.Payments.CountAsync(p => p.Status == PaymentStatus.PendingApproval, cancellationToken);
        var oldest = await queries
            .SelectListItems(open.OrderBy(c => c.RegisteredAt).ThenBy(c => c.Id).Take(10))
            .ToListAsync(cancellationToken);

        return new OverviewResponse(
            counts.Sum(c => c.Count),
            counts.Sum(c => c.Old),
            waiting,
            [.. Open.Select(s => new StatusCount(s, counts.Find(c => c.Status == s)?.Count ?? 0))],
            oldest);
    }
}

public static class OverviewEndpoints
{
    public static void MapOverview(this IEndpointRouteBuilder api) =>
        api.MapGet("/overview", async (OverviewService service, CancellationToken cancellationToken) =>
            TypedResults.Ok(await service.GetAsync(cancellationToken)))
            .WithTags("Overview")
            .RequireAuthorization(Access.Manager)
            .Returns<OverviewResponse>(200, 401, 403);
}
