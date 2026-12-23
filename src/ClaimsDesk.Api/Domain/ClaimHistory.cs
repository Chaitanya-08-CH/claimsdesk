namespace ClaimsDesk.Api.Domain;

/// <summary>A note. Never edited or deleted; the database account has no permission to do so.</summary>
public sealed class ClaimNote
{
    public required Guid Id { get; init; }
    public required Guid ClaimId { get; init; }
    public required Guid AuthorId { get; init; }
    public required string Body { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }
}

/// <summary>One line of a claim's history. Never edited or deleted.</summary>
public sealed class ClaimEvent
{
    public long Id { get; init; }
    public required Guid ClaimId { get; init; }
    public required Guid ActorId { get; init; }
    public required ClaimEventType Type { get; init; }
    public required ClaimEventData Data { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }
}

/// <summary>IDs, old and new values, stored as JSON. Names and payees are looked up when read.</summary>
public sealed record ClaimEventData
{
    public ClaimStatus? FromStatus { get; init; }
    public ClaimStatus? ToStatus { get; init; }
    public Guid? FromUserId { get; init; }
    public Guid? ToUserId { get; init; }
    public Guid? NoteId { get; init; }
    public Guid? PaymentId { get; init; }
    public bool? Automatic { get; init; }
    public string? Reason { get; init; }
}
