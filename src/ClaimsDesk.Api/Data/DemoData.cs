using System.Globalization;
using ClaimsDesk.Api.Domain;
using ClaimsDesk.Api.Features.Auth;
using ClaimsDesk.Api.Infrastructure;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace ClaimsDesk.Api.Data;

/// <summary>
/// Invented people, policies and claims. The random seed is fixed, so every demo looks the same
/// apart from dates, which follow today. Claims go through the domain rules like real ones.
/// </summary>
public sealed class DemoData
{
    private const int PolicyholderCount = 50;
    private const int PolicyCount = 60;
    private const int ClaimCount = 80;

    private static readonly string[] FirstNames =
    [
        "Amara", "Ben", "Carla", "Dmitri", "Elena", "Felix", "Grace", "Hassan", "Ingrid", "Jonah",
        "Keiko", "Luis", "Maya", "Nolan", "Odette", "Pavel", "Quinn", "Rosa", "Samir", "Tessa",
    ];

    private static readonly string[] LastNames =
    [
        "Abbott", "Barros", "Chandra", "Delgado", "Eriksen", "Fontaine", "Goldberg", "Haddad", "Ito", "Jansen",
        "Kowalski", "Lindqvist", "Mbeki", "Novak", "Okafor", "Petrov", "Quigley", "Rossi", "Sandoval", "Turner",
    ];

    private static readonly string[] AutoLosses =
    [
        "Rear-ended at a red light. Bumper and tail light need replacing.",
        "Hail dented the hood and roof while the car was parked outside.",
        "Hit a deer on a county road. The front grille and radiator are damaged.",
        "Slid on ice into a guard rail. Damage to the passenger side doors.",
        "Windshield cracked by gravel from a truck on the interstate.",
        "Side mirror and door scraped in a parking garage by another driver.",
    ];

    private static readonly string[] PropertyLosses =
    [
        "Kitchen pipe burst overnight. Water damage to the floor and lower cabinets.",
        "Wind tore shingles off the north side of the roof during a storm.",
        "Grease fire on the stove. Smoke damage in the kitchen and hallway.",
        "Tree branch fell on the garage and broke the roof and a window.",
        "Sump pump failed in heavy rain. The finished basement took on water.",
        "Break-in through the back door. The lock and frame need repair.",
    ];

    private static readonly string[] AutoPayees =
        ["Capitol Auto Body", "Prairie Glass Repair", "Midtown Collision Center", "Riverside Towing"];

    private static readonly string[] PropertyPayees =
        ["Heartland Roofing", "Clearwater Restoration", "Oak Street Carpentry", "Lakeside Plumbing"];

    private static readonly string[] Notes =
    [
        "Called the policyholder and confirmed the date and what happened.",
        "Received the repair estimate by phone. Waiting for the written copy.",
        "Photos match the description of the damage.",
        "Asked for a second estimate because the first one looked high.",
        "Policyholder prefers to be called after 5 pm.",
    ];

    private readonly AppDbContext _db;
    private readonly DateTimeOffset _now;
    private readonly Random _random = new(20261);
    private readonly List<AppUser> _adjusters = [];
    private readonly List<Policy> _policies = [];
    private AppUser _manager = null!;

    private DemoData(AppDbContext db, DateTimeOffset now)
    {
        _db = db;
        _now = now;
    }

    public static async Task SeedIfAskedAsync(
        IServiceProvider services, IConfiguration configuration, CancellationToken cancellationToken)
    {
        if (!configuration.GetValue("Seed:DemoData", false))
        {
            return;
        }

        var password = configuration["Seed:DemoPassword"] ?? "";
        if (password.Length is < PasswordRules.MinLength or > PasswordRules.MaxLength)
        {
            throw new InvalidOperationException(
                $"Set Seed__DemoPassword to {PasswordRules.MinLength} to {PasswordRules.MaxLength} characters.");
        }

        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        if (await db.Users.AnyAsync(cancellationToken))
        {
            return; // Demo data goes only into an empty database.
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var clock = scope.ServiceProvider.GetRequiredService<TimeProvider>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        await new DemoData(db, clock.GetUtcNow()).SeedAsync(users, password, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    /// <summary>Extra claims for the performance check. Run it on a seeded demo database only.</summary>
    public static async Task AddManyClaimsAsync(
        IServiceProvider services, int count, CancellationToken cancellationToken)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.ChangeTracker.AutoDetectChangesEnabled = false;
        var demo = new DemoData(db, scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow());
        demo._adjusters.AddRange(await db.ActiveAdjusters().OrderBy(u => u.Id).ToListAsync(cancellationToken));
        demo._policies.AddRange(await db.Policies.OrderBy(p => p.Id).ToListAsync(cancellationToken));
        demo._manager = await db.InRole(Roles.Manager).OrderBy(u => u.Id).FirstAsync(cancellationToken);
        await demo.AddClaimsAsync(count, cancellationToken);
    }

    private async Task SeedAsync(UserManager<AppUser> users, string password, CancellationToken cancellationToken)
    {
        _adjusters.Add(await AddUserAsync(users, "Dana Whitfield", Roles.Adjuster, 1000m, password));
        _adjusters.Add(await AddUserAsync(users, "Marcus Oyelaran", Roles.Adjuster, 2500m, password));
        _adjusters.Add(await AddUserAsync(users, "Priya Nair", Roles.Adjuster, 5000m, password));
        _manager = await AddUserAsync(users, "Helen Brandt", Roles.Manager, 0m, password);
        await AddUserAsync(users, "Tom Kessler", Roles.Admin, 0m, password);

        AddPolicies();
        await _db.SaveChangesAsync(cancellationToken);
        await AddClaimsAsync(ClaimCount, cancellationToken);
    }

    private static async Task<AppUser> AddUserAsync(
        UserManager<AppUser> users, string name, string role, decimal limit, string password)
    {
        var parts = name.Split(' ');
        var email = $"{parts[0]}@claimsdesk.example".ToLowerInvariant();
        var user = new AppUser
        {
            Id = Guid.CreateVersion7(),
            UserName = email,
            Email = email,
            DisplayName = name,
            PaymentLimit = limit,
        };
        (await users.CreateAsync(user, password)).ThrowIfFailed();
        (await users.AddToRoleAsync(user, role)).ThrowIfFailed();
        return user;
    }

    private void AddPolicies()
    {
        var holders = new List<Policyholder>();
        for (var i = 0; i < PolicyholderCount; i++)
        {
            // Steps through every pairing without repeating one.
            var first = FirstNames[i % FirstNames.Length];
            var last = LastNames[(i * 7 + i / FirstNames.Length) % LastNames.Length];
            holders.Add(new Policyholder
            {
                Id = Guid.CreateVersion7(),
                FullName = $"{first} {last}",
                Email = $"{first}.{last}@example.com".ToLowerInvariant(),
                Phone = string.Create(CultureInfo.InvariantCulture, $"515-555-{100 + i:D4}"),
            });
        }

        var today = DateOnly.FromDateTime(_now.UtcDateTime);
        for (var i = 0; i < PolicyCount; i++)
        {
            var type = i % 5 < 3 ? PolicyType.Auto : PolicyType.Property;
            var starts = today.AddDays(-_random.Next(200, 330));
            _policies.Add(new Policy
            {
                Id = Guid.CreateVersion7(),
                PolicyNumber = string.Create(
                    CultureInfo.InvariantCulture, $"{(type == PolicyType.Auto ? "AUT" : "PRP")}-{10_000 + i * 37}"),
                PolicyholderId = holders[i % holders.Count].Id,
                Type = type,
                StartsOn = starts,
                EndsOn = starts.AddYears(1).AddDays(-1),
                CoverageLimit = type == PolicyType.Auto
                    ? 5000m * _random.Next(2, 8)
                    : 25_000m * _random.Next(2, 9),
            });
        }

        _db.Policyholders.AddRange(holders);
        _db.Policies.AddRange(_policies);
    }

    private async Task AddClaimsAsync(int count, CancellationToken cancellationToken)
    {
        var numbers = await _db.Database.SqlQuery<long>(
            $"SELECT nextval('claim_numbers') AS \"Value\" FROM generate_series(1, {count})")
            .ToListAsync(cancellationToken);
        for (var i = 0; i < count; i++)
        {
            // Oldest first, so claim numbers follow registration.
            var daysAgo = 95.0 * (count - i) / count;
            AddClaim(numbers[i], _now.AddDays(-daysAgo).AddMinutes(-_random.Next(0, 300)));
        }

        _db.ChangeTracker.DetectChanges();
        await _db.SaveChangesAsync(cancellationToken);
    }

    private void AddClaim(long number, DateTimeOffset registeredAt)
    {
        var policy = Pick(_policies);
        var isAuto = policy.Type == PolicyType.Auto;
        var owner = Pick(_adjusters);
        var claim = new Claim
        {
            Id = Guid.CreateVersion7(registeredAt),
            ClaimNumber = string.Create(CultureInfo.InvariantCulture, $"CLM-{registeredAt.Year}-{number:D6}"),
            PolicyId = policy.Id,
            Type = policy.Type,
            LossDate = DateOnly.FromDateTime(registeredAt.UtcDateTime).AddDays(-_random.Next(0, 12)),
            Description = Pick(isAuto ? AutoLosses : PropertyLosses),
            RegisteredBy = owner.Id,
            RegisteredAt = registeredAt,
        };
        _db.Claims.Add(claim);

        // Steps are spread over the time the claim has existed, so nothing happens in the future.
        var step = 0;
        var gap = (_now - registeredAt) / 12;
        DateTimeOffset Next() => registeredAt + gap * step++;
        void Record(Guid actor, ClaimEventType type, ClaimEventData data, DateTimeOffset at) =>
            _db.RecordEvent(claim.Id, actor, type, data, at);

        Record(owner.Id, ClaimEventType.ClaimRegistered, new ClaimEventData(), Next());

        var ageDays = (_now - registeredAt).TotalDays;
        var outcome = _random.Next(100);
        if (ageDays < 12 && outcome < 45)
        {
            return; // New and waiting for an owner.
        }

        var assignedAt = Next();
        Check(claim.Assign(owner.Id));
        Record(_manager.Id, ClaimEventType.Assigned, new ClaimEventData { ToUserId = owner.Id }, assignedAt);
        if (outcome < 15)
        {
            return;
        }

        Check(claim.Start());
        Record(owner.Id, ClaimEventType.StatusChanged, Moved(ClaimStatus.New, ClaimStatus.InReview), Next());
        AddNote(claim.Id, owner.Id, Next());

        var totals = default(PaymentTotals);
        if (outcome < 78)
        {
            totals = AddPayment(claim, policy, owner, totals, isAuto, Next(), decide: outcome is < 25 or >= 40 ? Next() : null);
        }

        if (outcome is >= 45 and < 72 && totals is { Pending: 0, Approved: > 0 })
        {
            var at = Next();
            Check(claim.Settle(totals, at));
            Record(owner.Id, ClaimEventType.StatusChanged, Moved(ClaimStatus.InReview, ClaimStatus.Settled), at);
        }
        else if (outcome >= 86)
        {
            const string Reason = "The loss is caused by wear over time, which this policy doesn't cover.";
            var at = Next();
            Check(claim.Deny(Reason, totals, at));
            Record(
                owner.Id, ClaimEventType.StatusChanged,
                Moved(ClaimStatus.InReview, ClaimStatus.Denied) with { Reason = Reason }, at);
        }
    }

    private PaymentTotals AddPayment(
        Claim claim, Policy policy, AppUser owner, PaymentTotals totals, bool isAuto,
        DateTimeOffset requestedAt, DateTimeOffset? decide)
    {
        var payment = new Payment
        {
            Id = Guid.CreateVersion7(requestedAt),
            ClaimId = claim.Id,
            Payee = Pick(isAuto ? AutoPayees : PropertyPayees),
            Amount = _random.Next(20_000, isAuto ? 700_000 : 1_200_000) / 100m,
            Reason = "Repair work, as in the written estimate.",
            RequestedBy = owner.Id,
            RequestedAt = requestedAt,
            IdempotencyKey = Guid.CreateVersion7(),
        };
        if (payment.Submit(owner.PaymentLimit, policy.CoverageLimit, totals) is not null)
        {
            return totals;
        }

        _db.Payments.Add(payment);
        var data = new ClaimEventData { PaymentId = payment.Id };
        _db.RecordEvent(claim.Id, owner.Id, ClaimEventType.PaymentRequested, data, requestedAt);
        if (payment.Status == PaymentStatus.Approved)
        {
            _db.RecordEvent(
                claim.Id, owner.Id, ClaimEventType.PaymentApproved, data with { Automatic = true }, requestedAt);
        }
        else if (decide is { } decidedAt)
        {
            Check(payment.Approve(_manager.Id, decidedAt));
            _db.RecordEvent(claim.Id, _manager.Id, ClaimEventType.PaymentApproved, data, decidedAt);
        }

        return PaymentTotals.Of([payment]);
    }

    private void AddNote(Guid claimId, Guid authorId, DateTimeOffset at)
    {
        var note = new ClaimNote
        {
            Id = Guid.CreateVersion7(at),
            ClaimId = claimId,
            AuthorId = authorId,
            Body = Pick(Notes),
            CreatedAt = at,
        };
        _db.ClaimNotes.Add(note);
        _db.RecordEvent(claimId, authorId, ClaimEventType.NoteAdded, new ClaimEventData { NoteId = note.Id }, at);
    }

    private static ClaimEventData Moved(ClaimStatus from, ClaimStatus to) => new() { FromStatus = from, ToStatus = to };

    private static void Check(RuleError? error)
    {
        if (error is not null)
        {
            throw new InvalidOperationException($"Demo data broke a rule: {error.Code}.");
        }
    }

    private T Pick<T>(IReadOnlyList<T> items) => items[_random.Next(items.Count)];
}
