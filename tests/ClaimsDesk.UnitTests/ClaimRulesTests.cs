using ClaimsDesk.Api.Domain;

namespace ClaimsDesk.UnitTests;

public sealed class ClaimRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 23, 12, 0, 0, TimeSpan.Zero);
    private static readonly PaymentTotals None = new(0, 0);
    private static readonly PaymentTotals Paid = new(100, 0);
    private static readonly PaymentTotals Waiting = new(0, 100);

    public enum Move
    {
        Start,
        Settle,
        Deny,
        Reopen,
    }

    // Every status with every move. Null means allowed.
    [Theory]
    [InlineData(ClaimStatus.New, Move.Start, ClaimStatus.InReview)]
    [InlineData(ClaimStatus.New, Move.Settle, null)]
    [InlineData(ClaimStatus.New, Move.Deny, null)]
    [InlineData(ClaimStatus.New, Move.Reopen, null)]
    [InlineData(ClaimStatus.InReview, Move.Start, null)]
    [InlineData(ClaimStatus.InReview, Move.Settle, ClaimStatus.Settled)]
    [InlineData(ClaimStatus.InReview, Move.Deny, ClaimStatus.Denied)]
    [InlineData(ClaimStatus.InReview, Move.Reopen, null)]
    [InlineData(ClaimStatus.Settled, Move.Start, null)]
    [InlineData(ClaimStatus.Settled, Move.Settle, null)]
    [InlineData(ClaimStatus.Settled, Move.Deny, null)]
    [InlineData(ClaimStatus.Settled, Move.Reopen, ClaimStatus.InReview)]
    [InlineData(ClaimStatus.Denied, Move.Start, null)]
    [InlineData(ClaimStatus.Denied, Move.Settle, null)]
    [InlineData(ClaimStatus.Denied, Move.Deny, null)]
    [InlineData(ClaimStatus.Denied, Move.Reopen, ClaimStatus.InReview)]
    public void Only_listed_status_changes_are_allowed(ClaimStatus from, Move move, ClaimStatus? expected)
    {
        var claim = ClaimIn(from);

        var error = move switch
        {
            Move.Start => claim.Start(),
            Move.Settle => claim.Settle(Paid, Now),
            Move.Deny => claim.Deny("Not covered.", None, Now),
            _ => claim.Reopen(),
        };

        Assert.Equal(expected is null ? "invalid_transition" : null, error?.Code);
        Assert.Equal(expected ?? from, claim.Status);
    }

    [Fact]
    public void A_claim_without_an_owner_cannot_start()
    {
        Assert.Equal(RuleError.ClaimUnassigned, NewClaim().Start());
    }

    [Fact]
    public void Settling_needs_an_approved_payment_and_none_pending()
    {
        Assert.Equal(RuleError.PaymentRequired, ClaimIn(ClaimStatus.InReview).Settle(None, Now));
        Assert.Equal(RuleError.PaymentPending, ClaimIn(ClaimStatus.InReview).Settle(new(100, 1), Now));
    }

    [Fact]
    public void Denying_needs_no_pending_or_approved_payments()
    {
        Assert.Equal(RuleError.PaymentPending, ClaimIn(ClaimStatus.InReview).Deny("Reason", Waiting, Now));
        Assert.Equal(RuleError.PaymentsExist, ClaimIn(ClaimStatus.InReview).Deny("Reason", Paid, Now));
    }

    [Fact]
    public void Reopening_clears_the_reason_and_the_finish_date()
    {
        var claim = ClaimIn(ClaimStatus.Denied);
        Assert.Equal(Now, claim.FinishedAt);

        Assert.Null(claim.Reopen());

        Assert.Null(claim.DenialReason);
        Assert.Null(claim.FinishedAt);
    }

    [Theory]
    [InlineData(ClaimStatus.New, true)]
    [InlineData(ClaimStatus.InReview, true)]
    [InlineData(ClaimStatus.Settled, false)]
    [InlineData(ClaimStatus.Denied, false)]
    public void Only_open_claims_change_owner(ClaimStatus status, bool allowed)
    {
        Assert.Equal(allowed, ClaimIn(status).Assign(Guid.NewGuid()) is null);
    }

    [Theory]
    [InlineData(ClaimStatus.New, false)]
    [InlineData(ClaimStatus.InReview, true)]
    [InlineData(ClaimStatus.Settled, false)]
    [InlineData(ClaimStatus.Denied, false)]
    public void Payments_need_a_claim_in_review(ClaimStatus status, bool allowed)
    {
        Assert.Equal(allowed, ClaimIn(status).CheckRequestPayment() is null);
    }

    [Theory]
    [InlineData("2026-01-01", true)]
    [InlineData("2026-12-31", true)]
    [InlineData("2025-12-31", false)]
    [InlineData("2027-01-01", false)]
    public void A_policy_covers_its_first_and_last_day(string date, bool covered)
    {
        var policy = new Policy
        {
            Id = Guid.NewGuid(),
            PolicyNumber = "AUT-1",
            PolicyholderId = Guid.NewGuid(),
            Type = PolicyType.Auto,
            StartsOn = new DateOnly(2026, 1, 1),
            EndsOn = new DateOnly(2026, 12, 31),
            CoverageLimit = 1000,
        };

        Assert.Equal(covered, policy.Covers(DateOnly.Parse(date, null)));
    }

    private static Claim NewClaim() => new()
    {
        Id = Guid.NewGuid(),
        ClaimNumber = "CLM-2026-000001",
        PolicyId = Guid.NewGuid(),
        Type = PolicyType.Auto,
        LossDate = new DateOnly(2026, 12, 1),
        Description = "Rear-ended at a red light.",
        RegisteredBy = Guid.NewGuid(),
        RegisteredAt = Now,
    };

    private static Claim ClaimIn(ClaimStatus status)
    {
        var claim = NewClaim();
        Assert.Null(claim.Assign(Guid.NewGuid()));
        if (status != ClaimStatus.New)
        {
            Assert.Null(claim.Start());
        }

        if (status == ClaimStatus.Settled)
        {
            Assert.Null(claim.Settle(Paid, Now));
        }

        if (status == ClaimStatus.Denied)
        {
            Assert.Null(claim.Deny("Not covered.", None, Now));
        }

        return claim;
    }
}
