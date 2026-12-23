using System.Net;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace ClaimsDesk.ApiTests;

/// <summary>PRD section 9 as one table. Each row is tried as every role and signed out.</summary>
public sealed class PermissionTests(TestApp app) : IClassFixture<TestApp>
{
    private static readonly (string Method, string Route, string Roles)[] Rules =
    [
        ("POST", "auth/logout", "Adjuster Manager Admin"),
        ("GET", "auth/me", "Adjuster Manager Admin"),
        ("GET", "auth/csrf", "Adjuster Manager Admin"),
        ("POST", "auth/password", "Adjuster Manager Admin"),
        ("GET", "policies", "Adjuster Manager"),
        ("GET", "claims", "Adjuster Manager"),
        ("POST", "claims", "Adjuster Manager"),
        ("GET", "claims/{id:guid}", "Adjuster Manager"),
        ("GET", "claims/{id:guid}/events", "Adjuster Manager"),
        ("GET", "claims/{id:guid}/notes", "Adjuster Manager"),
        ("POST", "claims/{id:guid}/notes", "Adjuster Manager"),
        ("PUT", "claims/{id:guid}/assignee", "Manager"),
        ("POST", "claims/{id:guid}/start", "Adjuster"),
        ("POST", "claims/{id:guid}/settle", "Adjuster"),
        ("POST", "claims/{id:guid}/deny", "Adjuster"),
        ("POST", "claims/{id:guid}/reopen", "Manager"),
        ("POST", "claims/{id:guid}/payments", "Adjuster"),
        ("GET", "payments", "Manager"),
        ("POST", "payments/{id:guid}/approve", "Manager"),
        ("POST", "payments/{id:guid}/reject", "Manager"),
        ("GET", "overview", "Manager"),
        ("GET", "adjusters", "Manager"),
        ("GET", "users", "Admin"),
        ("POST", "users", "Admin"),
        ("PATCH", "users/{id:guid}", "Admin"),
    ];

    public static TheoryData<string, string, string, bool> Cases()
    {
        var cases = new TheoryData<string, string, string, bool>();
        foreach (var (method, route, roles) in Rules)
        {
            foreach (var role in new[] { "Adjuster", "Manager", "Admin" })
            {
                cases.Add(method, route, role, roles.Split(' ').Contains(role));
            }
        }

        return cases;
    }

    public static TheoryData<string, string> Routes() =>
        new(Rules.Select(r => new TheoryDataRow<string, string>(r.Method, r.Route)));

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task Each_role_can_do_exactly_what_the_table_says(string method, string route, string role, bool allowed)
    {
        using var client = await app.SignInAsAsync(role);

        var response = await CallAsync(client, method, route);

        if (allowed)
        {
            Assert.True(
                response.Status is not (HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden),
                $"{response.Status} {response.Text}");
            Assert.True((int)response.Status < 500, response.Text);
        }
        else
        {
            response.Is(HttpStatusCode.Forbidden, "forbidden");
        }
    }

    [Theory]
    [MemberData(nameof(Routes))]
    public async Task Signed_out_people_can_do_nothing(string method, string route) =>
        (await CallAsync(app.Anonymous(), method, route)).Is(HttpStatusCode.Unauthorized, "not_signed_in");

    [Theory]
    [MemberData(nameof(Routes))]
    public async Task Every_change_needs_the_antiforgery_header(string method, string route)
    {
        if (method == "GET")
        {
            return;
        }

        var role = Rules.Single(r => r.Method == method && r.Route == route).Roles.Split(' ')[0];
        using var client = await app.SignInAsAsync(role);

        (await CallAsync(client, method, route, csrf: false)).Is(HttpStatusCode.BadRequest, "invalid_csrf");
    }

    [Fact]
    public void Every_endpoint_is_in_the_table_and_names_a_policy()
    {
        _ = app.Host.Server; // Starts the app, which registers its routes.
        var endpoints = app.Host.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>();
        var actual = new List<string>();
        foreach (var endpoint in endpoints)
        {
            var route = endpoint.RoutePattern.RawText!;
            var isPublic = endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null;
            Assert.True(
                isPublic || endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>().Any(a => a.Policy is not null),
                $"{route} names no policy.");
            if (!isPublic)
            {
                var method = endpoint.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods.Single();
                actual.Add($"{method} {route.Replace("/api/v1/", "").TrimEnd('/')}");
            }
        }

        Assert.Equal(Rules.Select(r => $"{r.Method} {r.Route}").Order(), actual.Order());
    }

    private static Task<ApiResponse> CallAsync(ApiClient client, string method, string route, bool csrf = true) =>
        client.SendAsync(
            new HttpMethod(method),
            route.Replace("{id:guid}", Guid.NewGuid().ToString()) + (route == "policies" ? "?search=Holder" : ""),
            method == "GET" ? null : new { },
            ifMatch: "\"1\"",
            key: Guid.NewGuid(),
            csrf: csrf);
}
