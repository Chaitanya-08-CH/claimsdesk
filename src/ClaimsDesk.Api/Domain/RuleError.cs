namespace ClaimsDesk.Api.Domain;

/// <summary>A business rule that refuses an action. The code is part of the API contract.</summary>
public sealed record RuleError(string Code, string Message)
{
    public const string InvalidTransitionCode = "invalid_transition";

    public static readonly RuleError ClaimUnassigned =
        new("claim_unassigned", "Assign the claim to an adjuster first.");

    public static readonly RuleError PaymentPending =
        new("payment_pending", "A payment is still waiting for approval.");

    public static readonly RuleError PaymentRequired =
        new("payment_required", "A claim needs at least one approved payment before it can be settled.");

    public static readonly RuleError PaymentsExist =
        new("payments_exist", "A claim with an approved payment can't be denied.");

    public static readonly RuleError AlreadyDecided =
        new("already_decided", "This payment has already been decided.");

    public static readonly RuleError SelfApproval =
        new("self_approval", "You can't decide a payment that you requested.");

    public static readonly RuleError CoverageExceeded =
        new("coverage_exceeded", "This payment is more than the coverage left on the claim.");

    public static RuleError InvalidTransition(string message) => new(InvalidTransitionCode, message);
}
