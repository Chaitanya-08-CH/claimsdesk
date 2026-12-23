using System.Globalization;
using ClaimsDesk.Api.Data;
using ClaimsDesk.Api.Domain;
using ClaimsDesk.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace ClaimsDesk.Api.Features.Claims;

public sealed class ClaimCommands(AppDbContext db, ClaimQueries queries, TimeProvider clock)
{
    public const int MinReason = 10;
    public const int MaxReason = 500;

    public async Task<Result<VersionedClaim>> RegisterAsync(
        RegisterClaimRequest request, CurrentUser current, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var validator = new Validator();
        var description = validator.Text("description", request.Description, 10, 2000);
        if (!DateOnly.TryParseExact(
            request.LossDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var lossDate))
        {
            validator.Add("lossDate", "Enter the date of the loss.");
        }
        else if (lossDate > DateOnly.FromDateTime(now.UtcDateTime))
        {
            validator.Add("lossDate", "The loss date can't be in the future.");
        }

        var policy = await db.Policies.AsNoTracking()
            .SingleOrDefaultAsync(p => p.Id == request.PolicyId, cancellationToken);
        if (policy is null)
        {
            validator.Add("policyId", "Choose a policy.");
        }
        else if (!policy.Covers(lossDate))
        {
            validator.Add("lossDate", "The loss date must be inside the policy period.");
        }

        if (validator.Failure is { } invalid)
        {
            return invalid;
        }

        var number = await db.Database
            .SqlQueryRaw<long>($"SELECT nextval('{AppDbContext.ClaimNumberSequence}') AS \"Value\"")
            .SingleAsync(cancellationToken);
        var claim = new Claim
        {
            Id = Guid.CreateVersion7(now),
            ClaimNumber = string.Create(CultureInfo.InvariantCulture, $"CLM-{now.Year}-{number:D6}"),
            PolicyId = policy!.Id,
            Type = policy.Type,
            LossDate = lossDate,
            Description = description,
            RegisteredBy = current.Id,
            RegisteredAt = now,
        };
        db.Claims.Add(claim);
        Record(claim.Id, current, ClaimEventType.ClaimRegistered, new ClaimEventData());
        await db.SaveChangesAsync(cancellationToken);

        return (await queries.GetAsync(claim.Id, current, cancellationToken))!;
    }

    public async Task<Result<VersionedClaim>> AssignAsync(
        Guid claimId, uint? version, AssignRequest request, CurrentUser current, CancellationToken cancellationToken)
    {
        if (request.UserId is not { } assigneeId)
        {
            return new Failure.Invalid("userId", "Choose an adjuster.");
        }

        return await ChangeAsync(claimId, version, current, ownerOnly: false, async claim =>
        {
            var isAdjuster = await db.ActiveAdjusters().AnyAsync(u => u.Id == assigneeId, cancellationToken);
            if (!isAdjuster)
            {
                return new RuleError("assignee_not_adjuster", "Claims can be assigned only to active adjusters.");
            }

            var previous = claim.AssignedTo;
            if (claim.Assign(assigneeId) is { } error)
            {
                return error;
            }

            if (previous != assigneeId)
            {
                Record(claimId, current, ClaimEventType.Assigned, new ClaimEventData
                {
                    FromUserId = previous,
                    ToUserId = assigneeId,
                });
            }

            return null;
        }, cancellationToken);
    }

    public Task<Result<VersionedClaim>> StartAsync(
        Guid claimId, uint? version, CurrentUser current, CancellationToken cancellationToken) =>
        ChangeStatusAsync(claimId, version, current, ownerOnly: true, null, (c, _) => c.Start(), cancellationToken);

    public Task<Result<VersionedClaim>> SettleAsync(
        Guid claimId, uint? version, CurrentUser current, CancellationToken cancellationToken) =>
        ChangeStatusAsync(
            claimId, version, current, ownerOnly: true, null,
            (c, totals) => c.Settle(totals, clock.GetUtcNow()), cancellationToken);

    public async Task<Result<VersionedClaim>> DenyAsync(
        Guid claimId, uint? version, ReasonRequest request, CurrentUser current, CancellationToken cancellationToken)
    {
        var validator = new Validator();
        var reason = validator.Text("reason", request.Reason, MinReason, MaxReason);
        return validator.Failure is { } invalid
            ? invalid
            : await ChangeStatusAsync(
                claimId, version, current, ownerOnly: true, reason,
                (c, totals) => c.Deny(reason, totals, clock.GetUtcNow()), cancellationToken);
    }

    public async Task<Result<VersionedClaim>> ReopenAsync(
        Guid claimId, uint? version, ReasonRequest request, CurrentUser current, CancellationToken cancellationToken)
    {
        var validator = new Validator();
        var reason = validator.Text("reason", request.Reason, MinReason, MaxReason);
        return validator.Failure is { } invalid
            ? invalid
            : await ChangeStatusAsync(
                claimId, version, current, ownerOnly: false, reason, (c, _) => c.Reopen(), cancellationToken);
    }

    public async Task<Result<NoteView>> AddNoteAsync(
        Guid claimId, AddNoteRequest request, CurrentUser current, CancellationToken cancellationToken)
    {
        var validator = new Validator();
        var body = validator.Text("body", request.Body, 1, 4000);
        if (validator.Failure is { } invalid)
        {
            return invalid;
        }

        if (!await db.Claims.AnyAsync(c => c.Id == claimId, cancellationToken))
        {
            return Failure.Missing;
        }

        var now = clock.GetUtcNow();
        var note = new ClaimNote
        {
            Id = Guid.CreateVersion7(now),
            ClaimId = claimId,
            AuthorId = current.Id,
            Body = body,
            CreatedAt = now,
        };
        db.ClaimNotes.Add(note);
        Record(claimId, current, ClaimEventType.NoteAdded, new ClaimEventData { NoteId = note.Id });
        await db.SaveChangesAsync(cancellationToken);

        var author = await db.Users.Where(u => u.Id == current.Id)
            .Select(u => new Person(u.Id, u.DisplayName, u.IsActive)).SingleAsync(cancellationToken);
        return new NoteView(note.Id, author, note.Body, note.CreatedAt);
    }

    private Task<Result<VersionedClaim>> ChangeStatusAsync(
        Guid claimId,
        uint? version,
        CurrentUser current,
        bool ownerOnly,
        string? reason,
        Func<Claim, PaymentTotals, RuleError?> change,
        CancellationToken cancellationToken) =>
        ChangeAsync(claimId, version, current, ownerOnly, async claim =>
        {
            var from = claim.Status;
            var totals = await db.GetPaymentTotalsAsync(claimId, cancellationToken);
            if (change(claim, totals) is { } error)
            {
                return error;
            }

            Record(claimId, current, ClaimEventType.StatusChanged, new ClaimEventData
            {
                FromStatus = from,
                ToStatus = claim.Status,
                Reason = reason,
            });
            return null;
        }, cancellationToken);

    /// <summary>Lock, check the owner, check the version, apply the change and record it, all or nothing.</summary>
    private async Task<Result<VersionedClaim>> ChangeAsync(
        Guid claimId,
        uint? version,
        CurrentUser current,
        bool ownerOnly,
        Func<Claim, Task<RuleError?>> change,
        CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var claim = await db.LockClaimAsync(claimId, cancellationToken);
        if (claim is null)
        {
            return Failure.Missing;
        }

        if (ownerOnly && claim.AssignedTo != current.Id)
        {
            return Failure.NotOwner;
        }

        if (claim.Version != version)
        {
            return Failure.Conflict;
        }

        if (await change(claim) is { } error)
        {
            return error;
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return (await queries.GetAsync(claimId, current, cancellationToken))!;
    }

    private void Record(Guid claimId, CurrentUser actor, ClaimEventType type, ClaimEventData data) =>
        db.RecordEvent(claimId, actor.Id, type, data, clock.GetUtcNow());
}
