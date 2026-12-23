using System.Net;

namespace ClaimsDesk.ApiTests;

public sealed class UserTests(TestApp app) : IClassFixture<TestApp>
{
    private static readonly HttpMethod Patch = HttpMethod.Patch;

    [Fact]
    public async Task An_admin_creates_a_user_who_can_sign_in()
    {
        var admin = await app.SignInAsAsync("Admin");
        var body = new
        {
            email = "new.person@example.com",
            displayName = " New Person ",
            role = "Adjuster",
            paymentLimit = "750.50",
            password = TestApp.Password,
        };

        var created = await admin.PostAsync("users", body);

        created.Is(HttpStatusCode.Created);
        Assert.Equal("New Person", created.Json.Text("displayName"));
        Assert.Equal("750.50", created.Json.Text("paymentLimit"));
        Assert.DoesNotContain("assword", created.Text);
        (await app.Anonymous().PostAsync("auth/login", new { body.email, body.password })).Is(HttpStatusCode.OK);
        (await admin.PostAsync("users", body with { email = "NEW.person@example.com" })).HasFieldError("email");
    }

    [Theory]
    [InlineData("not-an-email", "Adjuster", "0.00", "long enough password", "email")]
    [InlineData("a@example.com", "Boss", "0.00", "long enough password", "role")]
    [InlineData("a@example.com", "Adjuster", "-1", "long enough password", "paymentLimit")]
    [InlineData("a@example.com", "Manager", "5.00", "long enough password", "paymentLimit")]
    [InlineData("a@example.com", "Adjuster", "0.00", "short", "password")]
    public async Task Bad_input_names_the_field(string email, string role, string limit, string password, string field)
    {
        var admin = await app.SignInAsAsync("Admin");

        (await admin.PostAsync("users", new { email, displayName = "X", role, paymentLimit = limit, password }))
            .HasFieldError(field);
    }

    [Fact]
    public async Task Deactivation_takes_effect_on_the_next_request()
    {
        var admin = await app.SignInAsAsync("Admin");
        var adjuster = await app.SignInAsAsync("Adjuster");

        (await admin.SendAsync(Patch, $"users/{adjuster.User!.Id}", new { isActive = false })).Is(HttpStatusCode.OK);

        (await adjuster.GetAsync("claims")).Is(HttpStatusCode.Unauthorized);
        (await app.Anonymous().PostAsync(
            "auth/login", new { email = adjuster.User.Email, password = TestApp.Password }))
            .Is(HttpStatusCode.Unauthorized);

        (await admin.SendAsync(Patch, $"users/{adjuster.User.Id}", new { isActive = true })).Is(HttpStatusCode.OK);
        (await adjuster.GetAsync("claims")).Is(HttpStatusCode.Unauthorized); // The old session stays dead.
        await app.SignInAsync(adjuster.User);
    }

    [Fact]
    public async Task A_new_role_takes_effect_at_once_and_clears_the_limit()
    {
        var admin = await app.SignInAsAsync("Admin");
        var person = await app.SignInAsAsync("Adjuster", 900);

        var changed = await admin.SendAsync(Patch, $"users/{person.User!.Id}", new { role = "Manager" });

        changed.Is(HttpStatusCode.OK);
        Assert.Equal("0.00", changed.Json.Text("paymentLimit"));
        (await person.GetAsync("overview")).Is(HttpStatusCode.OK);
    }

    [Fact]
    public async Task An_admin_can_set_a_new_password_which_also_unlocks_the_account()
    {
        var admin = await app.SignInAsAsync("Admin");
        var person = await app.SignInAsAsync("Adjuster");
        for (var i = 0; i < 5; i++)
        {
            await app.Anonymous().PostAsync("auth/login", new { email = person.User!.Email, password = "wrong" });
        }

        (await admin.SendAsync(Patch, $"users/{person.User!.Id}", new { password = "set by the admin" }))
            .Is(HttpStatusCode.OK);

        (await person.GetAsync("auth/me")).Is(HttpStatusCode.Unauthorized);
        (await app.Anonymous().PostAsync(
            "auth/login", new { email = person.User.Email, password = "set by the admin" })).Is(HttpStatusCode.OK);
    }

    [Fact]
    public async Task An_unknown_user_is_not_found()
    {
        var admin = await app.SignInAsAsync("Admin");

        (await admin.SendAsync(Patch, $"users/{Guid.NewGuid()}", new { displayName = "X" })).Is(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Managers_can_assign_only_active_adjusters()
    {
        var active = await app.AddUserAsync("Adjuster");
        var manager = await app.SignInAsAsync("Manager");

        var people = (await manager.GetAsync("adjusters")).Json.EnumerateArray().Select(p => p.Id()).ToList();

        Assert.Contains(active.Id, people);
        Assert.DoesNotContain(manager.User!.Id, people);
    }
}

/// <summary>Separate class, because it counts the admins in the database.</summary>
public sealed class LastAdminTests(TestApp app) : IClassFixture<TestApp>
{
    [Fact]
    public async Task There_is_always_one_active_admin()
    {
        var first = await app.SignInAsAsync("Admin");
        var ownPath = $"users/{first.User!.Id}";
        (await first.SendAsync(HttpMethod.Patch, ownPath, new { isActive = false }))
            .Is(HttpStatusCode.Conflict, "last_admin");
        (await first.SendAsync(HttpMethod.Patch, ownPath, new { role = "Manager" }))
            .Is(HttpStatusCode.Conflict, "last_admin");

        // Two admins removing each other at the same moment: only one may win.
        for (var round = 0; round < 5; round++)
        {
            var one = await app.SignInAsAsync("Admin");
            var two = await app.SignInAsAsync("Admin");
            await one.PrepareChangesAsync();
            await two.PrepareChangesAsync();
            await first.SendAsync(HttpMethod.Patch, ownPath, new { isActive = false });

            await Task.WhenAll(
                one.SendAsync(HttpMethod.Patch, $"users/{two.User!.Id}", new { isActive = false }),
                two.SendAsync(HttpMethod.Patch, $"users/{one.User!.Id}", new { isActive = false }));

            var survivors = 0;
            foreach (var admin in new[] { one, two })
            {
                survivors += (await admin.GetAsync("users")).Status == HttpStatusCode.OK ? 1 : 0;
            }

            Assert.True(survivors >= 1);
            var last = (await one.GetAsync("users")).Status == HttpStatusCode.OK ? one : two;
            (await last.SendAsync(HttpMethod.Patch, ownPath, new { isActive = true })).Is(HttpStatusCode.OK);
            first = await app.SignInAsync(first.User!);
            (await first.SendAsync(HttpMethod.Patch, $"users/{last.User!.Id}", new { isActive = false }))
                .Is(HttpStatusCode.OK);
        }
    }
}
