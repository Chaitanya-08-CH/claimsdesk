using System.Net;

namespace ClaimsDesk.ApiTests;

public sealed class PaymentTests(TestApp app) : IClassFixture<TestApp>
{
    private static readonly HttpMethod Post = HttpMethod.Post;

    [Theory]
    [InlineData("1000.00", "Approved")]
    [InlineData("1000.01", "PendingApproval")]
    public async Task The_adjusters_limit_decides_who_approves(string amount, string status)
    {
        var (adjuster, manager) = await TeamAsync(1000);
        var claim = await app.InReviewAsync(adjuster, manager);

        var response = await claim.PayAsync(adjuster, amount);

        response.Is(HttpStatusCode.Created);
        Assert.Equal(status, response.Json.Text("status"));
        Assert.Equal(amount, response.Json.Text("amount"));
    }

    [Fact]
    public async Task A_manager_approves_and_the_claim_can_settle()
    {
        var (adjuster, manager) = await TeamAsync(0);
        var claim = await app.InReviewAsync(adjuster, manager);
        var payment = await claim.PayAsync(adjuster, "400.00");
        (await claim.TryAsync(adjuster, Post, "settle")).Is(HttpStatusCode.Conflict, "payment_pending");

        var approved = await manager.PostAsync($"payments/{payment.Json.Id()}/approve");

        approved.Is(HttpStatusCode.OK);
        Assert.Equal(manager.User!.Id, approved.Json.GetProperty("decidedBy").Id());
        (await claim.TryAsync(adjuster, Post, "deny", new { reason = "Changed my mind." }))
            .Is(HttpStatusCode.Conflict, "payments_exist");
        await claim.DoAsync(adjuster, Post, "settle");
        (await claim.PayAsync(adjuster, "1.00")).Is(HttpStatusCode.Conflict, "invalid_transition");
        (await manager.PostAsync($"payments/{payment.Json.Id()}/approve"))
            .Is(HttpStatusCode.Conflict, "already_decided");
    }

    [Fact]
    public async Task A_rejected_payment_frees_its_coverage()
    {
        var (adjuster, manager) = await TeamAsync(0);
        var claim = await app.InReviewAsync(adjuster, manager, coverage: 500);
        var payment = await claim.PayAsync(adjuster, "500.00");
        (await claim.PayAsync(adjuster, "0.01")).Is(HttpStatusCode.Conflict, "coverage_exceeded");
        var path = $"payments/{payment.Json.Id()}/reject";

        (await manager.PostAsync(path, new { reason = "no" })).HasFieldError("reason");
        (await manager.PostAsync(path, new { reason = "The estimate is missing." })).Is(HttpStatusCode.OK);

        (await claim.TryAsync(adjuster, Post, "settle")).Is(HttpStatusCode.Conflict, "payment_required");
        (await claim.PayAsync(adjuster, "500.00")).Is(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Nobody_decides_their_own_payment_even_after_a_promotion()
    {
        var (adjuster, manager) = await TeamAsync(0);
        var admin = await app.SignInAsAsync("Admin");
        var claim = await app.InReviewAsync(adjuster, manager);
        var payment = await claim.PayAsync(adjuster, "400.00");
        await admin.SendAsync(HttpMethod.Patch, $"users/{adjuster.User!.Id}", new { role = "Manager" });

        var path = $"payments/{payment.Json.Id()}";
        (await adjuster.PostAsync($"{path}/approve")).Is(HttpStatusCode.Forbidden, "self_approval");
        (await adjuster.PostAsync($"{path}/reject", new { reason = "Changed my mind." }))
            .Is(HttpStatusCode.Forbidden, "self_approval");
        (await manager.PostAsync($"{path}/approve")).Is(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Only_the_owner_requests_payments()
    {
        var (adjuster, manager) = await TeamAsync(1000);
        var other = await app.SignInAsAsync("Adjuster", 1000);
        var claim = await app.InReviewAsync(adjuster, manager);

        (await claim.PayAsync(other, "10.00")).Is(HttpStatusCode.Forbidden, "forbidden");
    }

    [Theory]
    [InlineData("0.00")]
    [InlineData("-1.00")]
    [InlineData("1.005")]
    [InlineData("")]
    public async Task Bad_amounts_are_refused(string amount)
    {
        var (adjuster, manager) = await TeamAsync(1000);
        var claim = await app.InReviewAsync(adjuster, manager);

        (await claim.PayAsync(adjuster, amount)).HasFieldError("amount");
    }

    [Fact]
    public async Task Repeating_a_request_returns_the_first_payment()
    {
        var (adjuster, manager) = await TeamAsync(1000);
        var claim = await app.InReviewAsync(adjuster, manager);
        var second = await app.InReviewAsync(adjuster, manager);
        var key = Guid.NewGuid();
        var first = await claim.PayAsync(adjuster, "50.00", key);
        first.Is(HttpStatusCode.Created);
        await claim.DoAsync(adjuster, Post, "settle");

        var repeat = await claim.PayAsync(adjuster, "50.00", key);

        repeat.Is(HttpStatusCode.OK);
        Assert.Equal(first.Json.Id(), repeat.Json.Id());
        (await claim.PayAsync(adjuster, "50.01", key)).Is(HttpStatusCode.Conflict, "idempotency_mismatch");
        (await second.PayAsync(adjuster, "50.00", key)).Is(HttpStatusCode.Conflict, "idempotency_mismatch");
        (await adjuster.PostAsync($"claims/{claim.Id}/payments", new { payee = "A", amount = "1.00", reason = "B" }))
            .Is(HttpStatusCode.BadRequest, "idempotency_key_required");
    }

    [Fact]
    public async Task Simultaneous_requests_never_pass_the_coverage_limit()
    {
        var (adjuster, manager) = await TeamAsync(5000);
        var claim = await app.InReviewAsync(adjuster, manager, coverage: 1000);
        await adjuster.PostAsync("auth/csrf"); // Fetches the token before the race.

        var results = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => claim.PayAsync(adjuster, "300.00")));

        Assert.Equal(3, results.Count(r => r.Status == HttpStatusCode.Created));
        Assert.All(results.Where(r => r.Status != HttpStatusCode.Created),
            r => r.Is(HttpStatusCode.Conflict, "coverage_exceeded"));
        var detail = (await adjuster.GetAsync($"claims/{claim.Id}")).Json;
        Assert.Equal("900.00", detail.Text("approvedTotal"));
        Assert.Equal("100.00", detail.Text("remainingCoverage"));
    }

    [Fact]
    public async Task The_same_request_sent_ten_times_at_once_creates_one_payment()
    {
        var (adjuster, manager) = await TeamAsync(5000);
        var claim = await app.InReviewAsync(adjuster, manager);
        var key = Guid.NewGuid();
        await adjuster.PostAsync("auth/csrf");

        var results = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => claim.PayAsync(adjuster, "30.00", key)));

        Assert.Equal(1, results.Count(r => r.Status == HttpStatusCode.Created));
        Assert.Equal(9, results.Count(r => r.Status == HttpStatusCode.OK));
        Assert.Single(results.Select(r => r.Json.Id()).Distinct());
    }

    [Fact]
    public async Task The_same_key_on_two_claims_at_once_creates_one_payment()
    {
        var (adjuster, manager) = await TeamAsync(5000);
        await adjuster.PostAsync("auth/csrf");
        for (var round = 0; round < 5; round++)
        {
            var one = await app.InReviewAsync(adjuster, manager);
            var two = await app.InReviewAsync(adjuster, manager);
            var key = Guid.NewGuid();

            var results = await Task.WhenAll(one.PayAsync(adjuster, "30.00", key), two.PayAsync(adjuster, "30.00", key));

            Assert.Equal([HttpStatusCode.Created, HttpStatusCode.Conflict], results.Select(r => r.Status).Order());
        }
    }

    [Fact]
    public async Task Settling_and_paying_at_once_never_leaves_a_pending_payment_behind()
    {
        var (adjuster, manager) = await TeamAsync(100);
        await adjuster.PostAsync("auth/csrf");
        for (var round = 0; round < 8; round++)
        {
            var claim = await app.InReviewAsync(adjuster, manager);
            await claim.PayAsync(adjuster, "100.00");

            var settle = claim.TryAsync(adjuster, Post, "settle");
            var pay = claim.PayAsync(adjuster, "200.00");
            await Task.WhenAll(settle, pay);

            Assert.True(
                (await settle).Status == HttpStatusCode.OK ^ (await pay).Status == HttpStatusCode.Created,
                $"settle {(await settle).Status}, pay {(await pay).Status}");
        }
    }

    [Fact]
    public async Task Two_managers_deciding_at_once_make_one_decision()
    {
        var (adjuster, manager) = await TeamAsync(0);
        var second = await app.SignInAsAsync("Manager");
        var claim = await app.InReviewAsync(adjuster, manager);
        var path = $"payments/{(await claim.PayAsync(adjuster, "400.00")).Json.Id()}";

        var results = await Task.WhenAll(
            manager.PostAsync($"{path}/approve"),
            second.PostAsync($"{path}/reject", new { reason = "The estimate is missing." }));

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict], results.Select(r => r.Status).Order());
    }

    [Fact]
    public async Task Waiting_payments_are_listed_with_the_requesters_limit()
    {
        var (adjuster, manager) = await TeamAsync(250);
        var claim = await app.InReviewAsync(adjuster, manager);
        var payment = await claim.PayAsync(adjuster, "400.00");

        var list = (await manager.GetAsync("payments?status=PendingApproval&pageSize=100")).Json;

        var item = list.GetProperty("items").EnumerateArray().Single(i => i.Id() == payment.Json.Id());
        Assert.Equal("250.00", item.Text("requesterLimit"));
        Assert.Equal(claim.Id, item.GetProperty("claimId").GetGuid());
        (await manager.GetAsync("payments?status=Waiting")).HasFieldError("status");
    }

    private async Task<(ApiClient Adjuster, ApiClient Manager)> TeamAsync(decimal limit) =>
        (await app.SignInAsAsync("Adjuster", limit), await app.SignInAsAsync("Manager"));

    [Fact]
    public async Task A_new_record_shows_the_same_times_as_when_it_is_read_again()
    {
        var (adjuster, manager) = await TeamAsync(0);
        var claim = await app.InReviewAsync(adjuster, manager);
        // The clock has 7 decimals and PostgreSQL keeps 6, so the last one must not be a zero.
        app.Clock.Advance(TimeSpan.FromTicks(17 - (app.Clock.GetUtcNow().Ticks % 10)));
        var key = Guid.NewGuid();

        var first = await claim.PayAsync(adjuster, "5.00", key);
        var repeated = await claim.PayAsync(adjuster, "5.00", key);
        var approved = await manager.PostAsync($"payments/{first.Json.Id()}/approve");
        var readAgain = await claim.PayAsync(adjuster, "5.00", key);
        var note = await adjuster.PostAsync($"claims/{claim.Id}/notes", new { body = "Called the garage." });
        var notes = await adjuster.GetAsync($"claims/{claim.Id}/notes");

        Assert.Equal(first.Json.Text("requestedAt"), repeated.Json.Text("requestedAt"));
        Assert.Equal(approved.Json.Text("decidedAt"), readAgain.Json.Text("decidedAt"));
        Assert.Equal(note.Json.Text("createdAt"), notes.Json[0].Text("createdAt"));
    }
}
