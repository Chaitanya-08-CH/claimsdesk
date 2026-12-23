namespace ClaimsDesk.Api.Domain;

/// <summary>
/// A claim and its status rules. Who may act is decided by the services; this class decides
/// what the claim itself allows. Each action has a Check method, so the API can also explain
/// a blocked action before anyone tries it.
/// </summary>
public sealed class Claim
{
    public required Guid Id { get; init; }
    public required string ClaimNumber { get; init; }
    public required Guid PolicyId { get; init; }
    public Policy Policy { get; init; } = null!;
    public required PolicyType Type { get; init; }
    public required DateOnly LossDate { get; init; }
    public required string Description { get; init; }
    public required Guid RegisteredBy { get; init; }
    public required DateTimeOffset RegisteredAt { get; init; }

    public ClaimStatus Status { get; private set; } = ClaimStatus.New;
    public Guid? AssignedTo { get; private set; }
    public string? DenialReason { get; private set; }
    public DateTimeOffset? FinishedAt { get; private set; }

    /// <summary>PostgreSQL's xmin, used to detect edit conflicts.</summary>
    public uint Version { get; private set; }

    public bool IsOpen => Status is ClaimStatus.New or ClaimStatus.InReview;

    public RuleError? CheckAssign() =>
        IsOpen ? null : RuleError.InvalidTransition("Reopen the claim before you change its owner.");

    public RuleError? CheckStart()
    {
        if (Status != ClaimStatus.New)
        {
            return RuleError.InvalidTransition("Only a new claim can be started.");
        }

        return AssignedTo is null ? RuleError.ClaimUnassigned : null;
    }

    public RuleError? CheckSettle(PaymentTotals payments)
    {
        if (Status != ClaimStatus.InReview)
        {
            return RuleError.InvalidTransition("Only a claim in review can be settled.");
        }

        if (payments.Pending > 0)
        {
            return RuleError.PaymentPending;
        }

        return payments.Approved > 0 ? null : RuleError.PaymentRequired;
    }

    public RuleError? CheckDeny(PaymentTotals payments)
    {
        if (Status != ClaimStatus.InReview)
        {
            return RuleError.InvalidTransition("Only a claim in review can be denied.");
        }

        if (payments.Pending > 0)
        {
            return RuleError.PaymentPending;
        }

        return payments.Approved > 0 ? RuleError.PaymentsExist : null;
    }

    public RuleError? CheckReopen() =>
        IsOpen ? RuleError.InvalidTransition("Only a settled or denied claim can be reopened.") : null;

    public RuleError? CheckRequestPayment() =>
        Status == ClaimStatus.InReview
            ? null
            : RuleError.InvalidTransition("Payments can be requested only while the claim is in review.");

    public RuleError? Assign(Guid adjusterId)
    {
        if (CheckAssign() is { } error)
        {
            return error;
        }

        AssignedTo = adjusterId;
        return null;
    }

    public RuleError? Start()
    {
        if (CheckStart() is { } error)
        {
            return error;
        }

        Status = ClaimStatus.InReview;
        return null;
    }

    public RuleError? Settle(PaymentTotals payments, DateTimeOffset now)
    {
        if (CheckSettle(payments) is { } error)
        {
            return error;
        }

        Status = ClaimStatus.Settled;
        FinishedAt = now;
        return null;
    }

    public RuleError? Deny(string reason, PaymentTotals payments, DateTimeOffset now)
    {
        if (CheckDeny(payments) is { } error)
        {
            return error;
        }

        Status = ClaimStatus.Denied;
        DenialReason = reason;
        FinishedAt = now;
        return null;
    }

    public RuleError? Reopen()
    {
        if (CheckReopen() is { } error)
        {
            return error;
        }

        Status = ClaimStatus.InReview;
        DenialReason = null;
        FinishedAt = null;
        return null;
    }
}
