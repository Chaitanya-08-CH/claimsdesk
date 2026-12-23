using ClaimsDesk.Api.Data;
using ClaimsDesk.Api.Domain;
using ClaimsDesk.Api.Features.Claims;
using ClaimsDesk.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ClaimsDesk.Api.Features.Payments;

public sealed record RequestPaymentRequest(string? Payee, string? Amount, string? Reason);

public sealed record ApprovalItem(
    Guid Id,
    Guid ClaimId,
    string ClaimNumber,
    string Payee,
    decimal Amount,
    string Reason,
    PaymentStatus Status,
    Person RequestedBy,
    decimal RequesterLimit,
    DateTimeOffset RequestedAt);

/// <summary>Created is false when the same request was sent before.</summary>
public sealed record SubmittedPayment(PaymentView Payment, bool Created);

public sealed class PaymentService(AppDbContext db, ClaimQueries queries, TimeProvider clock)
{
    private static readonly RuleError KeyReused =
        new("idempotency_mismatch", "This key was already used for a different payment.");

    public async Task<Result<SubmittedPayment>> RequestAsync(
        Guid claimId, Guid key, RequestPaymentRequest request, CurrentUser current, CancellationToken cancellationToken)
    {
        var validator = new Validator();
        var payee = validator.Text("payee", request.Payee, 1, 150);
        var amount = validator.Money("amount", request.Amount, allowZero: false);
        var reason = validator.Text("reason", request.Reason, 1, 500);
        if (validator.Failure is { } invalid)
        {
            return invalid;
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var claim = await db.LockClaimAsync(claimId, cancellationToken);
        if (claim is null)
        {
            return Failure.Missing;
        }

        // A repeat gets its first answer, even if the claim has moved on since.
        var earlier = await db.Payments.AsNoTracking().SingleOrDefaultAsync(
            p => p.RequestedBy == current.Id && p.IdempotencyKey == key, cancellationToken);
        if (earlier is not null)
        {
            var same = earlier.ClaimId == claimId && earlier.Payee == payee
                && earlier.Amount == amount && earlier.Reason == reason;
            return same
                ? new SubmittedPayment(await queries.GetPaymentAsync(earlier, cancellationToken), Created: false)
                : KeyReused;
        }

        if (claim.AssignedTo != current.Id)
        {
            return Failure.NotOwner;
        }

        if (claim.CheckRequestPayment() is { } blocked)
        {
            return blocked;
        }

        var limit = await db.Users.Where(u => u.Id == current.Id)
            .Select(u => u.PaymentLimit).SingleAsync(cancellationToken);
        var coverage = await db.Policies.Where(p => p.Id == claim.PolicyId)
            .Select(p => p.CoverageLimit).SingleAsync(cancellationToken);
        var totals = await db.GetPaymentTotalsAsync(claimId, cancellationToken);

        var now = clock.GetUtcNow();
        var payment = new Payment
        {
            Id = Guid.CreateVersion7(now),
            ClaimId = claimId,
            Payee = payee,
            Amount = amount,
            Reason = reason,
            RequestedBy = current.Id,
            RequestedAt = now,
            IdempotencyKey = key,
        };
        if (payment.Submit(limit, coverage, totals) is { } refused)
        {
            return refused;
        }

        db.Payments.Add(payment);
        db.RecordEvent(
            claimId, current.Id, ClaimEventType.PaymentRequested, new ClaimEventData { PaymentId = payment.Id }, now);
        if (payment.Status == PaymentStatus.Approved)
        {
            db.RecordEvent(
                claimId, current.Id, ClaimEventType.PaymentApproved,
                new ClaimEventData { PaymentId = payment.Id, Automatic = true }, now);
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: AppDbContext.IdempotencyIndex,
        })
        {
            // The same key arrived for another claim at the same moment.
            return KeyReused;
        }

        await transaction.CommitAsync(cancellationToken);
        return new SubmittedPayment(await queries.GetPaymentAsync(payment, cancellationToken), Created: true);
    }

    public Task<Result<PaymentView>> ApproveAsync(
        Guid paymentId, CurrentUser current, CancellationToken cancellationToken) =>
        DecideAsync(
            paymentId, current, ClaimEventType.PaymentApproved, null,
            (payment, now) => payment.Approve(current.Id, now), cancellationToken);

    public async Task<Result<PaymentView>> RejectAsync(
        Guid paymentId, ReasonRequest request, CurrentUser current, CancellationToken cancellationToken)
    {
        var validator = new Validator();
        var reason = validator.Text("reason", request.Reason, ClaimCommands.MinReason, ClaimCommands.MaxReason);
        return validator.Failure is { } invalid
            ? invalid
            : await DecideAsync(
                paymentId, current, ClaimEventType.PaymentRejected, reason,
                (payment, now) => payment.Reject(current.Id, reason, now), cancellationToken);
    }

    public async Task<Result<PagedResponse<ApprovalItem>>> ListAsync(
        string? statusText, int? page, int? pageSize, CancellationToken cancellationToken)
    {
        var validator = new Validator();
        var status = validator.Choice<PaymentStatus>("status", statusText) ?? PaymentStatus.PendingApproval;
        var paging = PageRequest.Read(validator, page, pageSize);
        if (validator.Failure is { } invalid)
        {
            return invalid;
        }

        return await paging.ToPageAsync(
            from payment in db.Payments.AsNoTracking()
            join requester in db.Users on payment.RequestedBy equals requester.Id
            where payment.Status == status
            orderby payment.RequestedAt, payment.Id
            select new ApprovalItem(
                payment.Id,
                payment.ClaimId,
                payment.Claim.ClaimNumber,
                payment.Payee,
                payment.Amount,
                payment.Reason,
                payment.Status,
                new Person(requester.Id, requester.DisplayName, requester.IsActive),
                requester.PaymentLimit,
                payment.RequestedAt),
            cancellationToken);
    }

    private async Task<Result<PaymentView>> DecideAsync(
        Guid paymentId,
        CurrentUser current,
        ClaimEventType type,
        string? reason,
        Func<Payment, DateTimeOffset, RuleError?> decide,
        CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var claimId = await db.Payments.Where(p => p.Id == paymentId)
            .Select(p => (Guid?)p.ClaimId).SingleOrDefaultAsync(cancellationToken);
        if (claimId is not { } id || await db.LockClaimAsync(id, cancellationToken) is null)
        {
            return Failure.Missing;
        }

        // Read after the lock, so a decision made a moment ago is visible.
        var payment = await db.Payments.SingleAsync(p => p.Id == paymentId, cancellationToken);
        var now = clock.GetUtcNow();
        if (decide(payment, now) is { } error)
        {
            return error;
        }

        db.RecordEvent(id, current.Id, type, new ClaimEventData { PaymentId = paymentId, Reason = reason }, now);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return await queries.GetPaymentAsync(payment, cancellationToken);
    }
}
