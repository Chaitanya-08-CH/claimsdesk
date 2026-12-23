namespace ClaimsDesk.Api.Domain;

public sealed class Policyholder
{
    public required Guid Id { get; init; }
    public required string FullName { get; init; }
    public required string Email { get; init; }
    public string? Phone { get; init; }
}

public sealed class Policy
{
    public required Guid Id { get; init; }
    public required string PolicyNumber { get; init; }
    public required Guid PolicyholderId { get; init; }
    public Policyholder Policyholder { get; init; } = null!;
    public required PolicyType Type { get; init; }
    public required DateOnly StartsOn { get; init; }
    public required DateOnly EndsOn { get; init; }
    public required decimal CoverageLimit { get; init; }

    public bool Covers(DateOnly date) => date >= StartsOn && date <= EndsOn;
}
