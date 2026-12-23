namespace ClaimsDesk.Api.Data;

/// <summary>
/// A session that was signed out before its cookie ran out. The cookie itself stays valid, so
/// without this a copy of it would keep working.
/// </summary>
public sealed class EndedSession
{
    public required Guid Id { get; init; }

    /// <summary>After this the cookie is refused for its age, and the row can go.</summary>
    public required DateTimeOffset ExpiresAt { get; init; }
}
