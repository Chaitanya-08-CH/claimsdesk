using System.Security.Claims;
using ClaimsDesk.Api.Infrastructure;
using Microsoft.AspNetCore.Mvc;

namespace ClaimsDesk.Api.Features.Claims;

public static class ClaimEndpoints
{
    private static readonly int[] ReadProblems = [401, 403, 404];
    private static readonly int[] ChangeProblems = [400, 401, 403, 404, 409, 412, 428];
    private static readonly int[] ReasonProblems = [.. ChangeProblems, 422];

    public static void MapClaims(this IEndpointRouteBuilder api)
    {
        var claims = api.MapGroup("/claims").WithTags("Claims");

        claims.MapGet("", async (
            [AsParameters] ClaimFilter filter, ClaimsPrincipal principal, ClaimQueries queries,
            CancellationToken cancellationToken) =>
            (await queries.ListAsync(filter, CurrentUser.From(principal), cancellationToken))
                .Match(TypedResults.Ok, failure => failure.ToHttp()))
            .RequireAuthorization(Access.ClaimsTeam)
            .Returns<PagedResponse<ClaimListItem>>(200, 401, 403, 422);

        claims.MapPost("", async (
            RegisterClaimRequest request, ClaimsPrincipal principal, ClaimCommands commands, HttpResponse response,
            CancellationToken cancellationToken) =>
            (await commands.RegisterAsync(request, CurrentUser.From(principal), cancellationToken)).Match(
                saved =>
                {
                    response.Headers.ETag = EntityTag.Format(saved.Version);
                    return TypedResults.Created($"/api/v1/claims/{saved.Claim.Id}", saved.Claim);
                },
                failure => failure.ToHttp()))
            .RequireAuthorization(Access.ClaimsTeam)
            .Returns<ClaimDetail>(201, 400, 401, 403, 422);

        claims.MapGet("/{id:guid}", async (
            Guid id, ClaimsPrincipal principal, ClaimQueries queries, HttpResponse response,
            CancellationToken cancellationToken) =>
            await queries.GetAsync(id, CurrentUser.From(principal), cancellationToken) is { } found
                ? WithTag(response, found)
                : Failure.Missing.ToHttp())
            .RequireAuthorization(Access.ClaimsTeam)
            .Returns<ClaimDetail>(200, ReadProblems);

        claims.MapGet("/{id:guid}/events", async (
            Guid id, ClaimQueries queries, CancellationToken cancellationToken) =>
            (await queries.GetTimelineAsync(id, cancellationToken)).Match(TypedResults.Ok, failure => failure.ToHttp()))
            .RequireAuthorization(Access.ClaimsTeam)
            .Returns<IReadOnlyList<TimelineEntry>>(200, ReadProblems);

        claims.MapGet("/{id:guid}/notes", async (
            Guid id, ClaimQueries queries, CancellationToken cancellationToken) =>
            (await queries.GetNotesAsync(id, cancellationToken)).Match(TypedResults.Ok, failure => failure.ToHttp()))
            .RequireAuthorization(Access.ClaimsTeam)
            .Returns<IReadOnlyList<NoteView>>(200, ReadProblems);

        claims.MapPost("/{id:guid}/notes", async (
            Guid id, AddNoteRequest request, ClaimsPrincipal principal, ClaimCommands commands,
            CancellationToken cancellationToken) =>
            (await commands.AddNoteAsync(id, request, CurrentUser.From(principal), cancellationToken)).Match(
                note => TypedResults.Created((string?)null, note), failure => failure.ToHttp()))
            .RequireAuthorization(Access.ClaimsTeam)
            .Returns<NoteView>(201, 400, 401, 403, 404, 422);

        claims.MapPut("/{id:guid}/assignee", (
            Guid id, AssignRequest body, ClaimsPrincipal principal, ClaimCommands commands, HttpResponse response,
            [FromHeader(Name = "If-Match")] string? ifMatch, CancellationToken cancellationToken) =>
            ChangeAsync(response, ifMatch, version =>
                commands.AssignAsync(id, version, body, CurrentUser.From(principal), cancellationToken)))
            .RequireAuthorization(Access.Manager)
            .Returns<ClaimDetail>(200, ReasonProblems);

        claims.MapPost("/{id:guid}/start", (
            Guid id, ClaimsPrincipal principal, ClaimCommands commands, HttpResponse response,
            [FromHeader(Name = "If-Match")] string? ifMatch, CancellationToken cancellationToken) =>
            ChangeAsync(response, ifMatch, version =>
                commands.StartAsync(id, version, CurrentUser.From(principal), cancellationToken)))
            .RequireAuthorization(Access.Adjuster)
            .Returns<ClaimDetail>(200, ChangeProblems);

        claims.MapPost("/{id:guid}/settle", (
            Guid id, ClaimsPrincipal principal, ClaimCommands commands, HttpResponse response,
            [FromHeader(Name = "If-Match")] string? ifMatch, CancellationToken cancellationToken) =>
            ChangeAsync(response, ifMatch, version =>
                commands.SettleAsync(id, version, CurrentUser.From(principal), cancellationToken)))
            .RequireAuthorization(Access.Adjuster)
            .Returns<ClaimDetail>(200, ChangeProblems);

        claims.MapPost("/{id:guid}/deny", (
            Guid id, ReasonRequest body, ClaimsPrincipal principal, ClaimCommands commands, HttpResponse response,
            [FromHeader(Name = "If-Match")] string? ifMatch, CancellationToken cancellationToken) =>
            ChangeAsync(response, ifMatch, version =>
                commands.DenyAsync(id, version, body, CurrentUser.From(principal), cancellationToken)))
            .RequireAuthorization(Access.Adjuster)
            .Returns<ClaimDetail>(200, ReasonProblems);

        claims.MapPost("/{id:guid}/reopen", (
            Guid id, ReasonRequest body, ClaimsPrincipal principal, ClaimCommands commands, HttpResponse response,
            [FromHeader(Name = "If-Match")] string? ifMatch, CancellationToken cancellationToken) =>
            ChangeAsync(response, ifMatch, version =>
                commands.ReopenAsync(id, version, body, CurrentUser.From(principal), cancellationToken)))
            .RequireAuthorization(Access.Manager)
            .Returns<ClaimDetail>(200, ReasonProblems);
    }

    private static async Task<IResult> ChangeAsync(
        HttpResponse response, string? ifMatch, Func<uint?, Task<Result<VersionedClaim>>> change)
    {
        if (!EntityTag.TryRead(ifMatch, out var version))
        {
            return EntityTag.Missing();
        }

        return (await change(version)).Match(saved => WithTag(response, saved), failure => failure.ToHttp());
    }

    private static IResult WithTag(HttpResponse response, VersionedClaim claim)
    {
        response.Headers.ETag = EntityTag.Format(claim.Version);
        return TypedResults.Ok(claim.Claim);
    }
}
