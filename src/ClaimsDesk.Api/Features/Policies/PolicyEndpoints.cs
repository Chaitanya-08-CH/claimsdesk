using ClaimsDesk.Api.Data;
using ClaimsDesk.Api.Domain;
using ClaimsDesk.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace ClaimsDesk.Api.Features.Policies;

public sealed record PolicySummary(
    Guid Id,
    string PolicyNumber,
    string PolicyholderName,
    PolicyType Type,
    DateOnly StartsOn,
    DateOnly EndsOn,
    decimal CoverageLimit);

public sealed class PolicyService(AppDbContext db)
{
    private const int MaxResults = 20;

    public async Task<Result<IReadOnlyList<PolicySummary>>> SearchAsync(
        string? search, CancellationToken cancellationToken)
    {
        var validator = new Validator();
        var text = validator.Text("search", search, 2, 100);
        if (validator.Failure is { } invalid)
        {
            return invalid;
        }

        var match = new SearchPatterns(text);
        return await db.Policies.AsNoTracking()
            .Where(p => EF.Functions.ILike(p.PolicyNumber, match.Anywhere, SearchPatterns.Escape)
                || EF.Functions.ILike(p.Policyholder.FullName, match.NameStart, SearchPatterns.Escape)
                || EF.Functions.ILike(p.Policyholder.FullName, match.LaterWord, SearchPatterns.Escape))
            .OrderBy(p => p.Policyholder.FullName).ThenBy(p => p.PolicyNumber)
            .Take(MaxResults)
            .Select(p => new PolicySummary(
                p.Id, p.PolicyNumber, p.Policyholder.FullName, p.Type, p.StartsOn, p.EndsOn, p.CoverageLimit))
            .ToListAsync(cancellationToken);
    }
}

public static class PolicyEndpoints
{
    public static void MapPolicies(this IEndpointRouteBuilder api) =>
        api.MapGet("/policies", async (string? search, PolicyService service, CancellationToken cancellationToken) =>
            (await service.SearchAsync(search, cancellationToken)).Match(TypedResults.Ok, failure => failure.ToHttp()))
            .WithTags("Policies")
            .RequireAuthorization(Access.ClaimsTeam)
            .Returns<IReadOnlyList<PolicySummary>>(200, 401, 403, 422);
}
