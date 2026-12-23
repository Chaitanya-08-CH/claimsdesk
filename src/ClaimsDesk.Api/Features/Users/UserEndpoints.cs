using ClaimsDesk.Api.Features.Claims;
using ClaimsDesk.Api.Infrastructure;

namespace ClaimsDesk.Api.Features.Users;

public static class UserEndpoints
{
    public static void MapUsers(this IEndpointRouteBuilder api)
    {
        api.MapGet("/adjusters", async (UserService service, CancellationToken cancellationToken) =>
            TypedResults.Ok(await service.ListAdjustersAsync(cancellationToken)))
            .WithTags("Users")
            .RequireAuthorization(Access.Manager)
            .Returns<IReadOnlyList<Person>>(200, 401, 403);

        var users = api.MapGroup("/users").WithTags("Users")
            .RequireAuthorization(Access.Admin);

        users.MapGet("", async (
            int? page, int? pageSize, UserService service, CancellationToken cancellationToken) =>
            (await service.ListAsync(page, pageSize, cancellationToken))
                .Match(TypedResults.Ok, failure => failure.ToHttp()))
            .Returns<PagedResponse<UserView>>(200, 401, 403, 422);

        users.MapPost("", async (
            CreateUserRequest request, UserService service, CancellationToken cancellationToken) =>
            (await service.CreateAsync(request, cancellationToken)).Match(
                user => TypedResults.Created((string?)null, user), failure => failure.ToHttp()))
            .Returns<UserView>(201, 400, 401, 403, 422);

        users.MapPatch("/{id:guid}", async (
            Guid id, UpdateUserRequest request, UserService service, CancellationToken cancellationToken) =>
            (await service.UpdateAsync(id, request, cancellationToken))
                .Match(TypedResults.Ok, failure => failure.ToHttp()))
            .Returns<UserView>(200, 400, 401, 403, 404, 409, 422);
    }
}
