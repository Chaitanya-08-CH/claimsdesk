namespace ClaimsDesk.Api.Domain;

public enum PolicyType
{
    Auto,
    Property,
}

public enum ClaimStatus
{
    New,
    InReview,
    Settled,
    Denied,
}

public enum PaymentStatus
{
    PendingApproval,
    Approved,
    Rejected,
}

public enum ClaimEventType
{
    ClaimRegistered,
    Assigned,
    StatusChanged,
    NoteAdded,
    PaymentRequested,
    PaymentApproved,
    PaymentRejected,
}
