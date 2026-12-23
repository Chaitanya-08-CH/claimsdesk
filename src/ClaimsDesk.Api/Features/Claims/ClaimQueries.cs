using ClaimsDesk.Api.Data;
using ClaimsDesk.Api.Domain;
using ClaimsDesk.Api.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ClaimsDesk.Api.Features.Claims;

public sealed record ClaimFilter(
    [FromQuery(Name = "status")] string? Status,
    [FromQuery(Name = "type")] string? Type,
    [FromQuery(Name = "assignedTo")] string? AssignedTo,
    [FromQuery(Name = "search")] string? Search,
    [FromQuery(Name = "sort")] string? Sort,
    [FromQuery(Name = "page")] int? Page,
    [FromQuery(Name = "pageSize")] int? PageSize);

public sealed class ClaimQueries(AppDbContext db, TimeProvider clock)
{
    private const string OldestFirst = "registeredAt";
    private const string NewestFirst = "-registeredAt";

    public async Task<Result<PagedResponse<ClaimListItem>>> ListAsync(
        ClaimFilter filter, CurrentUser current, CancellationToken cancellationToken)
    {
        var validator = new Validator();
        var status = validator.Choice<ClaimStatus>("status", filter.Status);
        var type = validator.Choice<PolicyType>("type", filter.Type);
        var page = PageRequest.Read(validator, filter.Page, filter.PageSize);
        var search = filter.Search?.Trim() ?? "";
        if (search.Length > 100 || search.Contains('\0'))
        {
            validator.Add("search", "Use at most 100 ordinary characters.");
        }

        Guid? owner = null;
        if (filter.AssignedTo == "me")
        {
            owner = current.Id;
        }
        else if (Guid.TryParseExact(filter.AssignedTo, "D", out var id))
        {
            owner = id;
        }
        else if (!string.IsNullOrEmpty(filter.AssignedTo) && filter.AssignedTo != "none")
        {
            validator.Add("assignedTo", "Use a user ID, me or none.");
        }

        if (!string.IsNullOrEmpty(filter.Sort) && filter.Sort is not (OldestFirst or NewestFirst))
        {
            validator.Add("sort", $"Use {OldestFirst} or {NewestFirst}.");
        }

        if (validator.Failure is { } invalid)
        {
            return invalid;
        }

        var claims = db.Claims.AsNoTracking();
        if (status is not null)
        {
            claims = claims.Where(c => c.Status == status);
        }

        if (type is not null)
        {
            claims = claims.Where(c => c.Type == type);
        }

        if (filter.AssignedTo == "none")
        {
            claims = claims.Where(c => c.AssignedTo == null);
        }
        else if (owner is not null)
        {
            claims = claims.Where(c => c.AssignedTo == owner);
        }

        if (search.Length > 0)
        {
            var match = new SearchPatterns(search);
            claims = claims.Where(c => EF.Functions.ILike(c.ClaimNumber, match.Anywhere, SearchPatterns.Escape)
                || EF.Functions.ILike(c.Policy.Policyholder.FullName, match.NameStart, SearchPatterns.Escape)
                || EF.Functions.ILike(c.Policy.Policyholder.FullName, match.LaterWord, SearchPatterns.Escape));
        }

        claims = filter.Sort == OldestFirst
            ? claims.OrderBy(c => c.RegisteredAt).ThenBy(c => c.Id)
            : claims.OrderByDescending(c => c.RegisteredAt).ThenByDescending(c => c.Id);

        return await page.ToPageAsync(SelectListItems(claims), cancellationToken);
    }

    /// <summary>The list row, shared with the manager overview so both always agree.</summary>
    public IQueryable<ClaimListItem> SelectListItems(IQueryable<Claim> claims)
    {
        var now = clock.GetUtcNow();
        return claims.Select(c => new ClaimListItem(
            c.Id,
            c.ClaimNumber,
            c.Policy.Policyholder.FullName,
            c.Type,
            c.Status,
            db.Users.Where(u => u.Id == c.AssignedTo)
                .Select(u => new Person(u.Id, u.DisplayName, u.IsActive)).FirstOrDefault(),
            c.RegisteredAt,
            ((c.FinishedAt ?? now) - c.RegisteredAt).Days));
    }

    public async Task<VersionedClaim?> GetAsync(Guid id, CurrentUser current, CancellationToken cancellationToken)
    {
        var claim = await db.Claims.AsNoTracking()
            .Include(c => c.Policy).ThenInclude(p => p.Policyholder)
            .SingleOrDefaultAsync(c => c.Id == id, cancellationToken);
        if (claim is null)
        {
            return null;
        }

        var payments = await db.Payments.AsNoTracking()
            .Where(p => p.ClaimId == id)
            .OrderByDescending(p => p.RequestedAt).ThenByDescending(p => p.Id)
            .ToListAsync(cancellationToken);
        var people = await PeopleAsync(
            payments.SelectMany(p => new[] { p.RequestedBy, p.DecidedBy })
                .Append(claim.AssignedTo).Append(claim.RegisteredBy),
            cancellationToken);
        var totals = PaymentTotals.Of(payments);

        return new VersionedClaim(
            new ClaimDetail(
                claim.Id,
                claim.ClaimNumber,
                claim.Type,
                claim.Status,
                claim.LossDate,
                claim.Description,
                new ClaimPolicy(
                    claim.Policy.PolicyNumber,
                    claim.Policy.Policyholder.FullName,
                    claim.Policy.StartsOn,
                    claim.Policy.EndsOn,
                    claim.Policy.CoverageLimit),
                people.Find(claim.AssignedTo),
                people[claim.RegisteredBy],
                claim.RegisteredAt,
                claim.FinishedAt,
                claim.DenialReason,
                [.. payments.Select(p => ToView(p, people))],
                totals.Approved,
                totals.Pending,
                claim.Policy.CoverageLimit - totals.Committed,
                ActionsFor(claim, totals, current)),
            claim.Version);
    }

    public async Task<PaymentView> GetPaymentAsync(Payment payment, CancellationToken cancellationToken) =>
        ToView(payment, await PeopleAsync([payment.RequestedBy, payment.DecidedBy], cancellationToken));

    public async Task<Result<IReadOnlyList<NoteView>>> GetNotesAsync(Guid claimId, CancellationToken cancellationToken)
    {
        if (!await ExistsAsync(claimId, cancellationToken))
        {
            return Failure.Missing;
        }

        return await (
            from note in db.ClaimNotes
            join author in db.Users on note.AuthorId equals author.Id
            where note.ClaimId == claimId
            orderby note.CreatedAt descending, note.Id descending
            select new NoteView(
                note.Id, new Person(author.Id, author.DisplayName, author.IsActive), note.Body, note.CreatedAt))
            .ToListAsync(cancellationToken);
    }

    public async Task<Result<IReadOnlyList<TimelineEntry>>> GetTimelineAsync(
        Guid claimId, CancellationToken cancellationToken)
    {
        if (!await ExistsAsync(claimId, cancellationToken))
        {
            return Failure.Missing;
        }

        var events = await db.ClaimEvents.AsNoTracking()
            .Where(e => e.ClaimId == claimId).OrderByDescending(e => e.Id).ToListAsync(cancellationToken);
        var payments = await db.Payments.AsNoTracking()
            .Where(p => p.ClaimId == claimId).ToDictionaryAsync(p => p.Id, cancellationToken);
        var people = await PeopleAsync(
            events.SelectMany(e => new[] { e.ActorId, e.Data.FromUserId, e.Data.ToUserId }), cancellationToken);

        return events.ConvertAll(e =>
        {
            var payment = e.Data.PaymentId is { } id ? payments[id] : null;
            return new TimelineEntry(
                e.Id,
                e.Type,
                people[e.ActorId],
                e.CreatedAt,
                e.Data.FromStatus,
                e.Data.ToStatus,
                people.Find(e.Data.FromUserId),
                people.Find(e.Data.ToUserId),
                payment?.Payee,
                payment?.Amount,
                e.Data.Automatic,
                e.Data.Reason);
        });
    }

    private static ClaimActions ActionsFor(Claim claim, PaymentTotals totals, CurrentUser current)
    {
        // An action that makes no sense in this status is left out rather than shown as blocked.
        static ActionState? State(RuleError? error) =>
            error?.Code == RuleError.InvalidTransitionCode ? null : new ActionState(error is null, error?.Message);
        ActionState? ForOwner(RuleError? error) =>
            current.IsAdjuster && claim.AssignedTo == current.Id ? State(error) : null;
        ActionState? ForManager(RuleError? error) => current.IsManager ? State(error) : null;

        return new ClaimActions(
            Assign: ForManager(claim.CheckAssign()),
            Start: ForOwner(claim.CheckStart()),
            Settle: ForOwner(claim.CheckSettle(totals)),
            Deny: ForOwner(claim.CheckDeny(totals)),
            Reopen: ForManager(claim.CheckReopen()),
            RequestPayment: ForOwner(claim.CheckRequestPayment()));
    }

    private static PaymentView ToView(Payment payment, People people) => new(
        payment.Id,
        payment.Payee,
        payment.Amount,
        payment.Reason,
        payment.Status,
        people[payment.RequestedBy],
        payment.RequestedAt,
        people.Find(payment.DecidedBy),
        payment.DecidedAt,
        payment.RejectionReason);

    private Task<bool> ExistsAsync(Guid claimId, CancellationToken cancellationToken) =>
        db.Claims.AnyAsync(c => c.Id == claimId, cancellationToken);

    private async Task<People> PeopleAsync(IEnumerable<Guid?> ids, CancellationToken cancellationToken)
    {
        var wanted = ids.OfType<Guid>().Distinct().ToArray();
        return new People(await db.Users.AsNoTracking().Where(u => wanted.Contains(u.Id))
            .Select(u => new Person(u.Id, u.DisplayName, u.IsActive))
            .ToDictionaryAsync(p => p.Id, cancellationToken));
    }

    private sealed class People(Dictionary<Guid, Person> byId)
    {
        public Person this[Guid id] => byId[id];

        public Person? Find(Guid? id) => id is { } value ? byId[value] : null;
    }
}
