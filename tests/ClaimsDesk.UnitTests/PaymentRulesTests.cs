using System.Globalization;
using ClaimsDesk.Api.Domain;

namespace ClaimsDesk.UnitTests;

public sealed class PaymentRulesTests
{
    private static readonly Guid Adjuster = Guid.NewGuid();
    private static readonly Guid Manager = Guid.NewGuid();
    private static readonly DateTimeOffset Now = new(2026, 12, 23, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("999.99", PaymentStatus.Approved)]
    [InlineData("1000.00", PaymentStatus.Approved)]
    [InlineData("1000.01", PaymentStatus.PendingApproval)]
    public void The_limit_itself_is_approved_at_once(string amount, PaymentStatus expected)
    {
        var payment = NewPayment(amount);

        Assert.Null(payment.Submit(1000, 50_000, default));

        Assert.Equal(expected, payment.Status);
        Assert.Null(payment.DecidedBy);
        Assert.Equal(expected == PaymentStatus.Approved ? Now : null, payment.DecidedAt);
    }

    [Theory]
    [InlineData("200.00", true)]
    [InlineData("200.01", false)]
    public void Approved_and_pending_payments_both_use_up_coverage(string amount, bool allowed)
    {
        var error = NewPayment(amount).Submit(5000, 1000, new PaymentTotals(Approved: 500, Pending: 300));

        Assert.Equal(allowed ? null : RuleError.CoverageExceeded, error);
    }

    [Fact]
    public void Rejected_payments_give_their_coverage_back()
    {
        var rejected = NewPayment("700.00");
        rejected.Submit(0, 1000, default);
        rejected.Reject(Manager, "Estimate is missing.", Now);
        var pending = NewPayment("100.00");

        Assert.Equal(new PaymentTotals(0, 100), PaymentTotals.Of([rejected, pending]));
    }

    [Fact]
    public void Nobody_decides_their_own_payment()
    {
        var payment = NewPayment("10.00");

        Assert.Equal(RuleError.SelfApproval, payment.Approve(Adjuster, Now));
        Assert.Equal(RuleError.SelfApproval, payment.Reject(Adjuster, "Changed my mind.", Now));
        Assert.Equal(PaymentStatus.PendingApproval, payment.Status);
    }

    [Fact]
    public void A_payment_is_decided_once()
    {
        var payment = NewPayment("10.00");
        Assert.Null(payment.Approve(Manager, Now));

        Assert.Equal(RuleError.AlreadyDecided, payment.Reject(Manager, "Too late for this.", Now));
        Assert.Equal(PaymentStatus.Approved, payment.Status);
        Assert.Null(payment.RejectionReason);
    }

    private static Payment NewPayment(string amount) => new()
    {
        Id = Guid.NewGuid(),
        ClaimId = Guid.NewGuid(),
        Payee = "Capitol Auto Body",
        Amount = decimal.Parse(amount, CultureInfo.InvariantCulture),
        Reason = "Repair",
        RequestedBy = Adjuster,
        RequestedAt = Now,
        IdempotencyKey = Guid.NewGuid(),
    };
}
