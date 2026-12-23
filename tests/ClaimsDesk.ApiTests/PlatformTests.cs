using System.Net;
using System.Text;
using ClaimsDesk.Api.Domain;
using ClaimsDesk.Api.Infrastructure;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi;
using Npgsql;

namespace ClaimsDesk.ApiTests;

public sealed class PlatformTests(TestApp app) : IClassFixture<TestApp>
{
    [Theory]
    [InlineData("/health/live")]
    [InlineData("/health/ready")]
    public async Task Health_is_public(string path) => (await app.Anonymous().GetAsync(path)).Is(HttpStatusCode.OK);

    [Fact]
    public async Task Without_a_database_the_api_says_unavailable_and_is_not_ready()
    {
        var clock = new Microsoft.Extensions.Time.Testing.FakeTimeProvider(DateTimeOffset.UtcNow);
        await using var host = new TestHost("Host=127.0.0.1;Port=1;Database=x;Username=x;Timeout=2", clock);
        var client = app.Anonymous(host);

        (await client.GetAsync("/health/live")).Is(HttpStatusCode.OK);
        (await client.GetAsync("/health/ready")).Is(HttpStatusCode.ServiceUnavailable);
        (await client.PostAsync("auth/login", new { email = "a@example.com", password = "x" }))
            .Is(HttpStatusCode.ServiceUnavailable, "unavailable");
    }

    [Fact]
    public async Task Every_error_has_a_code_and_a_trace_id()
    {
        var response = await app.Anonymous().GetAsync("claims");

        response.Is(HttpStatusCode.Unauthorized, "not_signed_in");
        Assert.Equal("application/problem+json", response.Raw.Content.Headers.ContentType?.MediaType);
        Assert.False(string.IsNullOrEmpty(response.Json.Text("traceId")));
    }

    [Fact]
    public async Task Errors_made_by_endpoints_have_a_trace_id_too()
    {
        var manager = await app.SignInAsAsync("Manager");

        var response = await manager.GetAsync($"claims/{Guid.NewGuid()}");

        response.Is(HttpStatusCode.NotFound, "not_found");
        Assert.False(string.IsNullOrEmpty(response.Json.Text("traceId")));
    }

    [Fact]
    public async Task Errors_without_a_standard_type_in_the_framework_have_one_too()
    {
        var adjuster = await app.SignInAsAsync("Adjuster");
        var claim = await app.InReviewAsync(adjuster, await app.SignInAsAsync("Manager"));
        await using var host = app.CreateHost(new Dictionary<string, string> { ["RateLimits:SignInPerMinute"] = "1" });
        var client = app.Anonymous(host);
        var signIn = new { email = "x@example.com", password = "wrong" };
        await client.PostAsync("auth/login", signIn);

        var missingVersion = await adjuster.PostAsync($"claims/{claim.Id}/settle");
        var tooMany = await client.PostAsync("auth/login", signIn);

        missingVersion.Is(HttpStatusCode.PreconditionRequired, "if_match_required");
        tooMany.Is(HttpStatusCode.TooManyRequests, "too_many_requests");
        Assert.Equal("https://tools.ietf.org/html/rfc6585#section-3", TypeOf(missingVersion));
        Assert.Equal("https://tools.ietf.org/html/rfc6585#section-4", TypeOf(tooMany));

        static string? TypeOf(ApiResponse response) =>
            response.Json.TryGetProperty("type", out var type) ? type.GetString() : null;
    }

    [Fact]
    public async Task The_api_description_says_which_amounts_can_be_missing()
    {
        await using var scope = app.Host.Services.CreateAsyncScope();
        var provider = scope.ServiceProvider.GetRequiredKeyedService<IOpenApiDocumentProvider>(OpenApi.DocumentName);

        var document = await provider.GetOpenApiDocumentAsync(TestContext.Current.CancellationToken);

        Assert.Equal(JsonSchemaType.String | JsonSchemaType.Null, AmountIn("TimelineEntry"));
        Assert.Equal(JsonSchemaType.String, AmountIn("PaymentView"));

        JsonSchemaType? AmountIn(string schema) =>
            document.Components!.Schemas![schema].Properties!["amount"].Type;
    }

    [Theory]
    [InlineData("{", HttpStatusCode.BadRequest)]
    [InlineData("[]", HttpStatusCode.BadRequest)]
    [InlineData("{\"email\": 5}", HttpStatusCode.BadRequest)]
    public async Task Malformed_json_is_a_bad_request(string body, HttpStatusCode expected)
    {
        using var http = app.Host.CreateClient();
        using var content = new StringContent(body, Encoding.UTF8, "application/json");

        var response = await http.PostAsync("/api/v1/auth/login", content, TestContext.Current.CancellationToken);

        Assert.Equal(expected, response.StatusCode);
        Assert.Contains("bad_request", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Sign_in_accepts_only_json()
    {
        using var http = app.Host.CreateClient();
        using var content = new StringContent("{}", Encoding.UTF8, "text/plain");

        var response = await http.PostAsync("/api/v1/auth/login", content, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.UnsupportedMediaType, response.StatusCode);
    }

    [Fact]
    public async Task Unknown_api_addresses_are_not_found() =>
        (await app.Anonymous().GetAsync("nothing-here")).Is(HttpStatusCode.NotFound, "not_found");

    [Fact]
    public async Task A_wrong_method_is_named_as_such() =>
        (await app.Anonymous().SendAsync(HttpMethod.Delete, "claims"))
            .Is(HttpStatusCode.MethodNotAllowed, "method_not_allowed");

    [Fact]
    public async Task Security_headers_are_on_every_response()
    {
        var headers = (await app.Anonymous().GetAsync("claims")).Raw.Headers;

        Assert.Contains("default-src 'self'", headers.GetValues("Content-Security-Policy").Single());
        Assert.Equal("nosniff", headers.GetValues("X-Content-Type-Options").Single());
        Assert.True(headers.CacheControl?.NoStore);
    }

    [Theory]
    [InlineData("UPDATE claim_events SET type = 'x'")]
    [InlineData("DELETE FROM claim_events")]
    [InlineData("UPDATE claim_notes SET body = 'x'")]
    [InlineData("DELETE FROM claim_notes")]
    [InlineData("DELETE FROM payments")]
    [InlineData("DELETE FROM claims")]
    [InlineData("UPDATE policies SET coverage_limit = 1")]
    [InlineData("CREATE TABLE extra (id int)")]
    [InlineData("TRUNCATE claim_events")]
    public async Task The_app_account_cannot_rewrite_history_or_the_schema(string sql)
    {
        await using var connection = new NpgsqlConnection(app.AppConnection);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new NpgsqlCommand(sql, connection);

        var error = await Assert.ThrowsAsync<PostgresException>(
            () => command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken));

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, error.SqlState);
    }

    [Fact]
    public async Task The_model_has_no_change_without_a_migration() =>
        Assert.False(await app.QueryAsync(db => Task.FromResult(db.Database.HasPendingModelChanges())));

    [Fact]
    public async Task The_database_refuses_a_self_approved_payment()
    {
        var adjuster = await app.SignInAsAsync("Adjuster");
        var manager = await app.SignInAsAsync("Manager");
        var claim = await app.InReviewAsync(adjuster, manager);
        await claim.PayAsync(adjuster, "50.00");

        var error = await Assert.ThrowsAsync<PostgresException>(() => app.QueryAsync(db => db.Payments
            .Where(p => p.ClaimId == claim.Id)
            .ExecuteUpdateAsync(s => s
                .SetProperty(p => p.Status, PaymentStatus.Approved)
                .SetProperty(p => p.DecidedAt, DateTimeOffset.UtcNow)
                .SetProperty(p => p.DecidedBy, p => p.RequestedBy))));

        Assert.Equal("ck_payments_not_self_decided", error.ConstraintName);
    }
}
