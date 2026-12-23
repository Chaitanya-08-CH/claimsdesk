using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using ClaimsDesk.Api.Domain;

namespace ClaimsDesk.ApiTests;

public sealed partial class ClaimTests(TestApp app) : IClassFixture<TestApp>
{
    private static readonly HttpMethod Post = HttpMethod.Post;
    private static readonly HttpMethod Put = HttpMethod.Put;

    [Fact]
    public async Task Registering_gives_the_claim_a_number_and_the_policy_type()
    {
        var adjuster = await app.SignInAsAsync("Adjuster");
        var policy = await app.AddPolicyAsync(type: PolicyType.Property, holder: "Maya Delgado");

        var response = await adjuster.PostAsync("claims", new
        {
            policyId = policy.Id,
            lossDate = app.Today(),
            description = "  Pipe burst in the kitchen.  ",
        });

        response.Is(HttpStatusCode.Created);
        Assert.Matches(ClaimNumber(), response.Json.Text("claimNumber"));
        Assert.Equal("Property", response.Json.Text("type"));
        Assert.Equal("New", response.Json.Text("status"));
        Assert.Equal("Pipe burst in the kitchen.", response.Json.Text("description"));
        Assert.Equal("10000.00", response.Json.Text("remainingCoverage"));
        Assert.NotNull(response.ETag);
        Assert.Equal($"/api/v1/claims/{response.Json.Id()}", response.Raw.Headers.Location?.ToString());
    }

    [Theory]
    [InlineData(-100, true)]
    [InlineData(-101, false)]
    [InlineData(0, true)]
    [InlineData(1, false)]
    public async Task The_loss_date_must_be_covered_and_not_in_the_future(int offset, bool valid)
    {
        var adjuster = await app.SignInAsAsync("Adjuster");
        var policy = await app.AddPolicyAsync();

        var response = await adjuster.PostAsync(
            "claims", new { policyId = policy.Id, lossDate = app.Today(offset), description = "Hail on the hood." });

        if (valid)
        {
            response.Is(HttpStatusCode.Created);
        }
        else
        {
            response.HasFieldError("lossDate");
        }
    }

    [Fact]
    public async Task All_field_errors_come_back_together()
    {
        var adjuster = await app.SignInAsAsync("Adjuster");

        var response = await adjuster.PostAsync(
            "claims", new { policyId = Guid.NewGuid(), lossDate = "12/01/2026", description = "short" });

        response.HasFieldError("policyId");
        response.HasFieldError("lossDate");
        response.HasFieldError("description");
    }

    [Fact]
    public async Task A_manager_assigns_and_the_owner_starts()
    {
        var manager = await app.SignInAsAsync("Manager");
        var owner = await app.SignInAsAsync("Adjuster");
        var other = await app.SignInAsAsync("Adjuster");
        var claim = await app.RegisterAsync(manager);

        await claim.DoAsync(manager, Put, "assignee", new { userId = owner.User!.Id });
        (await claim.TryAsync(other, Post, "start")).Is(HttpStatusCode.Forbidden, "forbidden");
        await claim.DoAsync(owner, Post, "start");

        var detail = (await owner.GetAsync($"claims/{claim.Id}")).Json;
        Assert.Equal("InReview", detail.Text("status"));
        Assert.Equal(owner.User.Id, detail.GetProperty("owner").Id());
        (await claim.TryAsync(owner, Post, "start")).Is(HttpStatusCode.Conflict, "invalid_transition");
    }

    [Fact]
    public async Task Claims_go_only_to_active_adjusters()
    {
        var manager = await app.SignInAsAsync("Manager");
        var claim = await app.RegisterAsync(manager);

        (await claim.TryAsync(manager, Put, "assignee", new { userId = manager.User!.Id }))
            .Is(HttpStatusCode.Conflict, "assignee_not_adjuster");
        (await claim.TryAsync(manager, Put, "assignee", new { })).HasFieldError("userId");
    }

    [Fact]
    public async Task An_old_or_missing_version_is_refused()
    {
        var manager = await app.SignInAsAsync("Manager");
        var first = await app.AddUserAsync("Adjuster");
        var second = await app.AddUserAsync("Adjuster");
        var claim = await app.RegisterAsync(manager);
        var old = claim.ETag;
        await claim.DoAsync(manager, Put, "assignee", new { userId = first.Id });
        Assert.NotEqual(old, claim.ETag);

        var path = $"claims/{claim.Id}/assignee";
        (await manager.SendAsync(Put, path, new { userId = second.Id }, ifMatch: old))
            .Is(HttpStatusCode.PreconditionFailed, "edit_conflict");
        (await manager.SendAsync(Put, path, new { userId = second.Id }, ifMatch: "garbage"))
            .Is(HttpStatusCode.PreconditionFailed, "edit_conflict");
        (await manager.SendAsync(Put, path, new { userId = second.Id }))
            .Is(HttpStatusCode.PreconditionRequired, "if_match_required");

        var detail = (await manager.GetAsync($"claims/{claim.Id}")).Json;
        Assert.Equal(first.Id, detail.GetProperty("owner").Id());
    }

    [Fact]
    public async Task Two_simultaneous_edits_let_one_through()
    {
        var manager = await app.SignInAsAsync("Manager");
        var claim = await app.RegisterAsync(manager);
        var people = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => app.AddUserAsync("Adjuster")));
        await manager.GetAsync("auth/csrf");

        var results = await Task.WhenAll(people.Select(p => manager.SendAsync(
            Put, $"claims/{claim.Id}/assignee", new { userId = p.Id }, ifMatch: claim.ETag)));

        Assert.Equal(1, results.Count(r => r.Status == HttpStatusCode.OK));
        Assert.Equal(4, results.Count(r => r.Status == HttpStatusCode.PreconditionFailed));
    }

    [Fact]
    public async Task Denying_needs_a_reason_and_a_manager_can_reopen()
    {
        var manager = await app.SignInAsAsync("Manager");
        var adjuster = await app.SignInAsAsync("Adjuster");
        var claim = await app.InReviewAsync(adjuster, manager);

        (await claim.TryAsync(adjuster, Post, "deny", new { reason = "too short" })).HasFieldError("reason");
        await claim.DoAsync(adjuster, Post, "deny", new { reason = "Wear and tear is not covered." });
        var denied = (await adjuster.GetAsync($"claims/{claim.Id}")).Json;
        Assert.Equal("Wear and tear is not covered.", denied.Text("denialReason"));
        (await claim.TryAsync(manager, Put, "assignee", new { userId = adjuster.User!.Id }))
            .Is(HttpStatusCode.Conflict, "invalid_transition");

        await claim.DoAsync(manager, Post, "reopen", new { reason = "New photos arrived." });

        var timeline = (await manager.GetAsync($"claims/{claim.Id}/events")).Json.EnumerateArray().ToList();
        Assert.Equal("New photos arrived.", timeline[0].Text("reason"));
        Assert.Equal("Wear and tear is not covered.", timeline[1].Text("reason"));
        Assert.Equal("Denied", timeline[1].Text("toStatus"));
    }

    [Fact]
    public async Task The_timeline_records_every_step_with_its_actor()
    {
        var manager = await app.SignInAsAsync("Manager");
        var adjuster = await app.SignInAsAsync("Adjuster", 100);
        var claim = await app.InReviewAsync(adjuster, manager);
        (await adjuster.PostAsync($"claims/{claim.Id}/notes", new { body = "Called the policyholder." }))
            .Is(HttpStatusCode.Created);
        await claim.PayAsync(adjuster, "80.00");
        await claim.DoAsync(adjuster, Post, "settle");

        var timeline = (await manager.GetAsync($"claims/{claim.Id}/events")).Json.EnumerateArray().Reverse().ToList();

        Assert.Equal(
            ["ClaimRegistered", "Assigned", "StatusChanged", "NoteAdded", "PaymentRequested", "PaymentApproved", "StatusChanged"],
            timeline.Select(e => e.Text("type")!));
        Assert.Equal(manager.User!.Id, timeline[0].GetProperty("actor").Id());
        Assert.Equal(adjuster.User!.Id, timeline[1].GetProperty("toOwner").Id());
        Assert.Equal("80.00", timeline[5].Text("amount"));
        Assert.True(timeline[5].GetProperty("automatic").GetBoolean());
    }

    [Fact]
    public async Task Notes_are_shown_newest_first_and_need_text()
    {
        var manager = await app.SignInAsAsync("Manager");
        var claim = await app.RegisterAsync(manager);
        await manager.PostAsync($"claims/{claim.Id}/notes", new { body = "First" });
        app.Clock.Advance(TimeSpan.FromSeconds(1));
        await manager.PostAsync($"claims/{claim.Id}/notes", new { body = "<b>Second</b>" });

        (await manager.PostAsync($"claims/{claim.Id}/notes", new { body = "   " })).HasFieldError("body");
        (await manager.PostAsync($"claims/{Guid.NewGuid()}/notes", new { body = "Lost" })).Is(HttpStatusCode.NotFound);

        var notes = (await manager.GetAsync($"claims/{claim.Id}/notes")).Json.EnumerateArray();
        Assert.Equal(["<b>Second</b>", "First"], notes.Select(n => n.Text("body")!));
    }

    [Fact]
    public async Task Only_actions_this_person_can_take_are_offered()
    {
        var manager = await app.SignInAsAsync("Manager");
        var owner = await app.SignInAsAsync("Adjuster");
        var other = await app.SignInAsAsync("Adjuster");
        var claim = await app.InReviewAsync(owner, manager);

        var forOwner = (await owner.GetAsync($"claims/{claim.Id}")).Json.GetProperty("actions");
        var forOther = (await other.GetAsync($"claims/{claim.Id}")).Json.GetProperty("actions");
        var forManager = (await manager.GetAsync($"claims/{claim.Id}")).Json.GetProperty("actions");

        Assert.False(forOwner.GetProperty("settle").GetProperty("available").GetBoolean());
        Assert.Contains("approved payment", forOwner.GetProperty("settle").Text("blockedReason"));
        Assert.True(forOwner.GetProperty("deny").GetProperty("available").GetBoolean());
        Assert.Equal(JsonValueKind.Null, forOwner.GetProperty("assign").ValueKind);
        Assert.Equal(JsonValueKind.Null, forOwner.GetProperty("start").ValueKind); // Already started.
        Assert.All(forOther.EnumerateObject(), a => Assert.Equal(JsonValueKind.Null, a.Value.ValueKind));
        Assert.True(forManager.GetProperty("assign").GetProperty("available").GetBoolean());
        Assert.Equal(JsonValueKind.Null, forManager.GetProperty("requestPayment").ValueKind);
    }

    [GeneratedRegex(@"^CLM-\d{4}-\d{6}$")]
    private static partial Regex ClaimNumber();
}

/// <summary>Separate class, because it counts the claims in the database.</summary>
public sealed class ClaimListTests(TestApp app) : IClassFixture<TestApp>
{
    [Fact]
    public async Task Filters_paging_and_the_overview_agree()
    {
        var manager = await app.SignInAsAsync("Manager");
        var ana = await app.SignInAsAsync("Adjuster", 5000);
        var ben = await app.SignInAsAsync("Adjuster");
        await app.RegisterAsync(manager, await app.AddPolicyAsync(holder: "Rosa Quigley"));
        app.Clock.Advance(TimeSpan.FromSeconds(1));
        await app.RegisterAsync(manager, await app.AddPolicyAsync(holder: "Samir 100% Haddad", type: PolicyType.Property));
        var settled = await app.InReviewAsync(ana, manager);
        await settled.PayAsync(ana, "10.00");
        await settled.DoAsync(ana, HttpMethod.Post, "settle");
        app.Clock.Advance(TimeSpan.FromDays(31));
        manager = await app.SignInAsync(manager.User!);
        ana = await app.SignInAsync(ana.User!);
        ben = await app.SignInAsync(ben.User!);
        var recent = await app.InReviewAsync(ben, manager);
        await recent.PayAsync(ben, "10.00");

        async Task<int> CountAsync(ApiClient client, string query) =>
            (await client.GetAsync($"claims?{query}")).Json.GetProperty("total").GetInt32();

        Assert.Equal(4, await CountAsync(manager, ""));
        Assert.Equal(2, await CountAsync(manager, "status=New"));
        Assert.Equal(1, await CountAsync(manager, "status=InReview"));
        Assert.Equal(1, await CountAsync(manager, "type=Property"));
        Assert.Equal(2, await CountAsync(manager, "assignedTo=none"));
        Assert.Equal(1, await CountAsync(ana, "assignedTo=me"));
        Assert.Equal(1, await CountAsync(manager, $"assignedTo={ben.User!.Id}"));
        Assert.Equal(1, await CountAsync(manager, "search=quig"));
        Assert.Equal(1, await CountAsync(manager, "search=100%25"));
        Assert.Equal(0, await CountAsync(manager, "search=uigley"));
        Assert.Equal(4, await CountAsync(manager, "search=CLM-"));

        var oldest = (await manager.GetAsync("claims?sort=registeredAt&pageSize=1")).Json;
        Assert.Equal("Rosa Quigley", oldest.GetProperty("items")[0].Text("policyholderName"));
        Assert.Equal(31, oldest.GetProperty("items")[0].GetProperty("ageDays").GetInt32());
        var newest = (await manager.GetAsync("claims?pageSize=1")).Json;
        Assert.Equal(recent.Id, newest.GetProperty("items")[0].Id());
        var page2 = (await manager.GetAsync("claims?pageSize=3&page=2")).Json;
        Assert.Equal(1, page2.GetProperty("items").GetArrayLength());

        var overview = (await manager.GetAsync("overview")).Json;
        Assert.Equal(3, overview.GetProperty("openClaims").GetInt32());
        Assert.Equal(2, overview.GetProperty("openOver30Days").GetInt32());
        Assert.Equal(1, overview.GetProperty("paymentsWaiting").GetInt32());
        Assert.Equal([2, 1], overview.GetProperty("openByStatus").EnumerateArray()
            .Select(s => s.GetProperty("count").GetInt32()));
        Assert.Equal(3, overview.GetProperty("oldestOpen").GetArrayLength());

        foreach (var bad in new[]
        {
            "status=Open", "status=1", "type=Boat", "assignedTo=x", "sort=name", "page=0", "pageSize=101",
        })
        {
            (await manager.GetAsync($"claims?{bad}")).Is(HttpStatusCode.UnprocessableEntity);
        }
    }

    [Fact]
    public async Task Policy_search_shows_no_contact_details()
    {
        var adjuster = await app.SignInAsAsync("Adjuster");
        var policy = await app.AddPolicyAsync(holder: "Ingrid Lindqvist");

        var byName = await adjuster.GetAsync("policies?search=lindq");
        var byNumber = await adjuster.GetAsync($"policies?search={policy.PolicyNumber}");

        Assert.Equal(policy.Id, Assert.Single(byName.Json.EnumerateArray()).Id());
        Assert.Equal(policy.Id, Assert.Single(byNumber.Json.EnumerateArray()).Id());
        Assert.DoesNotContain("@", byName.Text);
        (await adjuster.GetAsync("policies?search=x")).HasFieldError("search");
    }
}
