namespace ClaimsDesk.Api.Domain;

/// <summary>What has been promised on a claim so far. Rejected payments don't count.</summary>
public readonly record struct PaymentTotals(decimal Approved, decimal Pending)
{
    public decimal Committed => Approved + Pending;

    public static PaymentTotals Of(IEnumerable<Payment> payments)
    {
        decimal approved = 0, pending = 0;
        foreach (var payment in payments)
        {
            switch (payment.Status)
            {
                case PaymentStatus.Approved:
                    approved += payment.Amount;
                    break;
                case PaymentStatus.PendingApproval:
                    pending += payment.Amount;
                    break;
                case PaymentStatus.Rejected:
                default:
                    break;
            }
        }

        return new PaymentTotals(approved, pending);
    }
}
