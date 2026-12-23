namespace ClaimsDesk.Api.Domain;

public sealed class Payment
{
    public required Guid Id { get; init; }
    public required Guid ClaimId { get; init; }
    public Claim Claim { get; init; } = null!;
    public required string Payee { get; init; }
    public required decimal Amount { get; init; }
    public required string Reason { get; init; }
    public required Guid RequestedBy { get; init; }
    public required DateTimeOffset RequestedAt { get; init; }
    public required Guid IdempotencyKey { get; init; }

    public PaymentStatus Status { get; private set; } = PaymentStatus.PendingApproval;

    /// <summary>Null while pending, and when the payment was within the adjuster's own limit.</summary>
    public Guid? DecidedBy { get; private set; }
    public DateTimeOffset? DecidedAt { get; private set; }
    public string? RejectionReason { get; private set; }

    /// <summary>Checks coverage and approves the payment at once when it is within the limit.</summary>
    public RuleError? Submit(decimal adjusterLimit, decimal coverageLimit, PaymentTotals existing)
    {
        if (existing.Committed + Amount > coverageLimit)
        {
            return RuleError.CoverageExceeded;
        }

        if (Amount <= adjusterLimit)
        {
            Status = PaymentStatus.Approved;
            DecidedAt = RequestedAt;
        }

        return null;
    }

    public RuleError? Approve(Guid managerId, DateTimeOffset now) =>
        Decide(managerId, now, PaymentStatus.Approved, null);

    public RuleError? Reject(Guid managerId, string reason, DateTimeOffset now) =>
        Decide(managerId, now, PaymentStatus.Rejected, reason);

    private RuleError? Decide(Guid managerId, DateTimeOffset now, PaymentStatus outcome, string? reason)
    {
        if (managerId == RequestedBy)
        {
            return RuleError.SelfApproval;
        }

        if (Status != PaymentStatus.PendingApproval)
        {
            return RuleError.AlreadyDecided;
        }

        Status = outcome;
        DecidedBy = managerId;
        DecidedAt = now;
        RejectionReason = reason;
        return null;
    }
}
