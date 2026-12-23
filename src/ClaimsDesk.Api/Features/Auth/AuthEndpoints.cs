using System.Security.Claims;
using ClaimsDesk.Api.Infrastructure;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace ClaimsDesk.Api.Features.Auth;

public static class AuthEndpoints
{
    public static void MapAuth(this IEndpointRouteBuilder api)
    {
        var auth = api.MapGroup("/auth").WithTags("Auth");

        auth.MapPost("/login", async (
            LoginRequest request, AuthService service, HttpContext http, CancellationToken cancellationToken) =>
            await service.SignInAsync(http, request, cancellationToken) is { } me
                ? TypedResults.Ok(me)
                : Problems.Create(
                    401, "sign_in_failed",
                    "The email or password is wrong. After 5 wrong passwords an account is locked for 15 minutes."))
            .AllowAnonymous()
            .WithMetadata(new SkipAntiforgery())
            .RequireRateLimiting(RateLimits.SignIn)
            .Returns<MeResponse>(200, 400, 401, 415, 429);

        auth.MapPost("/logout", async (HttpContext http) =>
        {
            await http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return TypedResults.NoContent();
        }).RequireAuthorization(Access.SignedIn).Returns(204, 400, 401);

        auth.MapGet("/me", async (
            ClaimsPrincipal principal, AuthService service, CancellationToken cancellationToken) =>
            TypedResults.Ok(await service.GetMeAsync(CurrentUser.From(principal).Id, cancellationToken)))
            .RequireAuthorization(Access.SignedIn).Returns<MeResponse>(200, 401);

        auth.MapGet("/csrf", (HttpContext http, IAntiforgery antiforgery) =>
            TypedResults.Ok(new CsrfResponse(antiforgery.GetAndStoreTokens(http).RequestToken!)))
            .RequireAuthorization(Access.SignedIn).Returns<CsrfResponse>(200, 401);

        auth.MapPost("/password", async (
            ChangePasswordRequest request, ClaimsPrincipal principal, AuthService service, HttpContext http) =>
            (await service.ChangePasswordAsync(http, CurrentUser.From(principal), request))
                .Match(_ => TypedResults.NoContent(), failure => failure.ToHttp()))
            .RequireAuthorization(Access.SignedIn).Returns(204, 400, 401, 422);
    }
}
