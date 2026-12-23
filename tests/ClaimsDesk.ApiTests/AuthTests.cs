using System.Net;

namespace ClaimsDesk.ApiTests;

public sealed class AuthTests(TestApp app) : IClassFixture<TestApp>
{
    [Fact]
    public async Task Signing_in_returns_the_person_and_a_protected_cookie()
    {
        var user = await app.AddUserAsync("Adjuster", 1500);
        var client = app.Anonymous();

        var response = await client.PostAsync(
            "auth/login", new { email = user.Email!.ToUpperInvariant(), password = TestApp.Password });

        response.Is(HttpStatusCode.OK);
        Assert.Equal("Adjuster", response.Json.Text("role"));
        Assert.Equal("1500.00", response.Json.Text("paymentLimit"));
        var cookie = response.Raw.Headers.GetValues("Set-Cookie").Single();
        Assert.StartsWith("__Host-claimsdesk-session=", cookie);
        foreach (var flag in new[] { "secure", "httponly", "samesite=strict" })
        {
            Assert.Contains(flag, cookie, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task Signing_out_ends_the_session()
    {
        var client = await app.SignInAsAsync("Manager");

        (await client.PostAsync("auth/logout")).Is(HttpStatusCode.NoContent);

        (await client.GetAsync("auth/me")).Is(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_copied_cookie_stops_working_after_sign_out_but_other_devices_stay_signed_in()
    {
        var user = await app.AddUserAsync("Adjuster");
        var elsewhere = await app.SignInAsync(user);
        var client = app.Anonymous();
        var signIn = await client.PostAsync("auth/login", new { email = user.Email, password = TestApp.Password });
        client.User = user;
        var copy = signIn.Raw.Headers.GetValues("Set-Cookie").Single().Split(';')[0];
        Assert.Equal(HttpStatusCode.OK, await StatusWithAsync(copy));

        (await client.PostAsync("auth/logout")).Is(HttpStatusCode.NoContent);

        Assert.Equal(HttpStatusCode.Unauthorized, await StatusWithAsync(copy));
        (await elsewhere.GetAsync("auth/me")).Is(HttpStatusCode.OK);
    }

    private async Task<HttpStatusCode> StatusWithAsync(string cookie)
    {
        using var http = app.Host.CreateClient(new() { BaseAddress = new("https://localhost"), HandleCookies = false });
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/auth/me");
        request.Headers.Add("Cookie", cookie);
        using var response = await http.SendAsync(request);
        return response.StatusCode;
    }

    [Fact]
    public async Task Five_wrong_passwords_lock_the_account_without_saying_so()
    {
        var user = await app.AddUserAsync("Adjuster");
        var client = app.Anonymous();
        var unknown = await client.PostAsync("auth/login", new { email = "nobody@example.com", password = "wrong" });
        for (var i = 0; i < 5; i++)
        {
            var wrong = await client.PostAsync("auth/login", new { email = user.Email, password = "wrong" });
            wrong.Is(HttpStatusCode.Unauthorized, "sign_in_failed");
            Assert.Equal(unknown.Json.Text("title"), wrong.Json.Text("title"));
        }

        var right = await client.PostAsync("auth/login", new { email = user.Email, password = TestApp.Password });

        right.Is(HttpStatusCode.Unauthorized, "sign_in_failed");
        Assert.Equal(unknown.Json.Text("title"), right.Json.Text("title"));
    }

    [Fact]
    public async Task Sign_in_is_limited_to_ten_tries_a_minute()
    {
        await using var host = app.CreateHost(new Dictionary<string, string> { ["RateLimits:SignInPerMinute"] = "10" });
        var client = app.Anonymous(host);
        for (var i = 0; i < 10; i++)
        {
            (await client.PostAsync("auth/login", new { email = $"x{i}@example.com", password = "wrong" }))
                .Is(HttpStatusCode.Unauthorized);
        }

        (await client.PostAsync("auth/login", new { email = "x@example.com", password = "wrong" }))
            .Is(HttpStatusCode.TooManyRequests, "too_many_requests");
    }

    [Fact]
    public async Task A_new_password_signs_out_other_devices_but_not_this_one()
    {
        var user = await app.AddUserAsync("Adjuster");
        var here = await app.SignInAsync(user);
        var elsewhere = await app.SignInAsync(user);

        (await here.PostAsync("auth/password", new { currentPassword = "wrong", newPassword = "a much better one" }))
            .HasFieldError("currentPassword");
        (await here.PostAsync("auth/password", new { currentPassword = TestApp.Password, newPassword = "short" }))
            .HasFieldError("newPassword");
        (await here.PostAsync("auth/password", new { currentPassword = TestApp.Password, newPassword = TestApp.Password }))
            .HasFieldError("newPassword");
        (await here.PostAsync("auth/password", new { currentPassword = TestApp.Password, newPassword = "a much better one" }))
            .Is(HttpStatusCode.NoContent);

        (await here.GetAsync("auth/me")).Is(HttpStatusCode.OK);
        (await elsewhere.GetAsync("auth/me")).Is(HttpStatusCode.Unauthorized);
        (await app.Anonymous().PostAsync("auth/login", new { email = user.Email, password = "a much better one" }))
            .Is(HttpStatusCode.OK);
    }
}

/// <summary>Separate class, because these tests move the clock.</summary>
public sealed class SessionTimeTests(TestApp app) : IClassFixture<TestApp>
{
    [Fact]
    public async Task Sessions_end_after_30_idle_minutes_or_8_hours()
    {
        var idle = await app.SignInAsAsync("Manager");
        var busy = await app.SignInAsAsync("Manager");

        app.Clock.Advance(TimeSpan.FromMinutes(14));
        (await idle.GetAsync("auth/me")).Is(HttpStatusCode.OK);
        (await busy.GetAsync("auth/me")).Is(HttpStatusCode.OK);
        app.Clock.Advance(TimeSpan.FromMinutes(29));
        (await busy.GetAsync("auth/me")).Is(HttpStatusCode.OK);
        app.Clock.Advance(TimeSpan.FromMinutes(2));
        (await idle.GetAsync("auth/me")).Is(HttpStatusCode.Unauthorized);

        for (var minutes = 45; minutes + 25 < 8 * 60; minutes += 25)
        {
            app.Clock.Advance(TimeSpan.FromMinutes(25));
            (await busy.GetAsync("auth/me")).Is(HttpStatusCode.OK);
        }

        app.Clock.Advance(TimeSpan.FromMinutes(25));
        (await busy.GetAsync("auth/me")).Is(HttpStatusCode.Unauthorized);
    }
}
