using ClaimsDesk.Api.Domain;

namespace ClaimsDesk.Api.Features.Claims;

public sealed record RegisterClaimRequest(Guid? PolicyId, string? LossDate, string? Description);

public sealed record AssignRequest(Guid? UserId);

public sealed record ReasonRequest(string? Reason);

public sealed record AddNoteRequest(string? Body);

public sealed record Person(Guid Id, string DisplayName, bool IsActive);

public sealed record ClaimListItem(
    Guid Id,
    string ClaimNumber,
    string PolicyholderName,
    PolicyType Type,
    ClaimStatus Status,
    Person? Owner,
    DateTimeOffset RegisteredAt,
    int AgeDays);

public sealed record ClaimPolicy(
    string PolicyNumber, string PolicyholderName, DateOnly StartsOn, DateOnly EndsOn, decimal CoverageLimit);

public sealed record PaymentView(
    Guid Id,
    string Payee,
    decimal Amount,
    string Reason,
    PaymentStatus Status,
    Person RequestedBy,
    DateTimeOffset RequestedAt,
    Person? DecidedBy,
    DateTimeOffset? DecidedAt,
    string? RejectionReason);

/// <summary>Whether an action works now. BlockedReason explains why not.</summary>
public sealed record ActionState(bool Available, string? BlockedReason);

/// <summary>Actions that fit this person and the claim's status. The others are null.</summary>
public sealed record ClaimActions(
    ActionState? Assign,
    ActionState? Start,
    ActionState? Settle,
    ActionState? Deny,
    ActionState? Reopen,
    ActionState? RequestPayment);

public sealed record ClaimDetail(
    Guid Id,
    string ClaimNumber,
    PolicyType Type,
    ClaimStatus Status,
    DateOnly LossDate,
    string Description,
    ClaimPolicy Policy,
    Person? Owner,
    Person RegisteredBy,
    DateTimeOffset RegisteredAt,
    DateTimeOffset? FinishedAt,
    string? DenialReason,
    IReadOnlyList<PaymentView> Payments,
    decimal ApprovedTotal,
    decimal PendingTotal,
    decimal RemainingCoverage,
    ClaimActions Actions);

public sealed record NoteView(Guid Id, Person Author, string Body, DateTimeOffset CreatedAt);

public sealed record TimelineEntry(
    long Id,
    ClaimEventType Type,
    Person Actor,
    DateTimeOffset CreatedAt,
    ClaimStatus? FromStatus,
    ClaimStatus? ToStatus,
    Person? FromOwner,
    Person? ToOwner,
    string? Payee,
    decimal? Amount,
    bool? Automatic,
    string? Reason);

/// <summary>A claim and the version to send back in If-Match.</summary>
public sealed record VersionedClaim(ClaimDetail Claim, uint Version);
