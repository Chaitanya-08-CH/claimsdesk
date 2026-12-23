using System.Text.Json;
using System.Text.Json.Serialization;
using ClaimsDesk.Api.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClaimsDesk.Api.Data;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options)
    : IdentityDbContext<AppUser, IdentityRole<Guid>, Guid>(options)
{
    public const string ClaimNumberSequence = "claim_numbers";
    public const string IdempotencyIndex = "ix_payments_requested_by_idempotency_key";

    private static readonly JsonSerializerOptions EventJson = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
    };

    public DbSet<Policyholder> Policyholders => Set<Policyholder>();
    public DbSet<Policy> Policies => Set<Policy>();
    public DbSet<Claim> Claims => Set<Claim>();
    public DbSet<ClaimNote> ClaimNotes => Set<ClaimNote>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<ClaimEvent> ClaimEvents => Set<ClaimEvent>();
    public DbSet<EndedSession> EndedSessions => Set<EndedSession>();

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        TrimTimes();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(
        bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        TrimTimes();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    /// <summary>
    /// PostgreSQL keeps times to the microsecond and .NET is ten times finer. Cutting the rest off
    /// before saving makes a new record show the same time as when it is read again.
    /// </summary>
    private void TrimTimes()
    {
        var times = ChangeTracker.Entries()
            .Where(entry => entry.State is EntityState.Added or EntityState.Modified)
            .SelectMany(entry => entry.Properties);
        foreach (var property in times)
        {
            if (property.CurrentValue is DateTimeOffset time && time.Ticks % TimeSpan.TicksPerMicrosecond is > 0 and var rest)
            {
                property.CurrentValue = time.AddTicks(-rest);
            }
        }
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<decimal>().HavePrecision(12, 2);
        configurationBuilder.Properties<PolicyType>().HaveConversion<string>().HaveMaxLength(20);
        configurationBuilder.Properties<ClaimStatus>().HaveConversion<string>().HaveMaxLength(20);
        configurationBuilder.Properties<PaymentStatus>().HaveConversion<string>().HaveMaxLength(20);
        configurationBuilder.Properties<ClaimEventType>().HaveConversion<string>().HaveMaxLength(40);
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.HasSequence<long>(ClaimNumberSequence);
        ConfigureIdentity(builder);
        builder.Entity<EndedSession>().Property(s => s.Id).ValueGeneratedNever();
        builder.Entity<Policyholder>(ConfigurePolicyholders);
        builder.Entity<Policy>(ConfigurePolicies);
        builder.Entity<Claim>(ConfigureClaims);
        builder.Entity<ClaimNote>(ConfigureNotes);
        builder.Entity<Payment>(ConfigurePayments);
        builder.Entity<ClaimEvent>(ConfigureEvents);
    }

    private static void ConfigureIdentity(ModelBuilder builder)
    {
        builder.Entity<AppUser>(user =>
        {
            user.ToTable("users", t => t.HasCheckConstraint("ck_users_payment_limit", "payment_limit >= 0"));
            user.Property(u => u.DisplayName).HasMaxLength(100);
            user.Property(u => u.IsActive).HasDefaultValue(true).HasSentinel(true);
        });
        builder.Entity<IdentityRole<Guid>>().ToTable("roles");
        builder.Entity<IdentityUserRole<Guid>>(link =>
        {
            link.ToTable("user_roles");
            link.HasIndex(l => l.UserId).IsUnique(); // Each user has exactly one role.
        });
        builder.Entity<IdentityUserClaim<Guid>>().ToTable("user_claims");
        builder.Entity<IdentityUserLogin<Guid>>().ToTable("user_logins");
        builder.Entity<IdentityUserToken<Guid>>().ToTable("user_tokens");
        builder.Entity<IdentityRoleClaim<Guid>>().ToTable("role_claims");
    }

    private static void ConfigurePolicyholders(EntityTypeBuilder<Policyholder> holder)
    {
        holder.Property(h => h.Id).ValueGeneratedNever();
        holder.Property(h => h.FullName).HasMaxLength(150);
        holder.Property(h => h.Email).HasMaxLength(254);
        holder.Property(h => h.Phone).HasMaxLength(30);
    }

    private static void ConfigurePolicies(EntityTypeBuilder<Policy> policy)
    {
        policy.ToTable(t =>
        {
            t.HasCheckConstraint("ck_policies_type", "type IN ('Auto', 'Property')");
            t.HasCheckConstraint("ck_policies_period", "ends_on > starts_on");
            t.HasCheckConstraint("ck_policies_coverage_limit", "coverage_limit > 0");
        });
        policy.Property(p => p.Id).ValueGeneratedNever();
        policy.Property(p => p.PolicyNumber).HasMaxLength(20);
        policy.HasIndex(p => p.PolicyNumber).IsUnique();
        policy.HasOne(p => p.Policyholder).WithMany().HasForeignKey(p => p.PolicyholderId)
            .OnDelete(DeleteBehavior.Restrict);
    }

    private static void ConfigureClaims(EntityTypeBuilder<Claim> claim)
    {
        claim.ToTable(t =>
        {
            t.HasCheckConstraint("ck_claims_type", "type IN ('Auto', 'Property')");
            t.HasCheckConstraint("ck_claims_status", "status IN ('New', 'InReview', 'Settled', 'Denied')");
            t.HasCheckConstraint("ck_claims_description", "char_length(description) >= 10");
            t.HasCheckConstraint("ck_claims_denial_reason", "(status = 'Denied') = (denial_reason IS NOT NULL)");
            t.HasCheckConstraint(
                "ck_claims_finished_at", "(status IN ('Settled', 'Denied')) = (finished_at IS NOT NULL)");
            t.HasCheckConstraint("ck_claims_owner", "status = 'New' OR assigned_to IS NOT NULL");
        });
        claim.Property(c => c.Id).ValueGeneratedNever();
        claim.Property(c => c.ClaimNumber).HasMaxLength(20);
        claim.Property(c => c.Description).HasMaxLength(2000);
        claim.Property(c => c.DenialReason).HasMaxLength(500);
        claim.Property(c => c.Version).IsRowVersion();
        claim.HasIndex(c => c.ClaimNumber).IsUnique();
        claim.HasIndex(c => new { c.Status, c.RegisteredAt });
        claim.HasIndex(c => new { c.AssignedTo, c.Status });
        claim.HasOne(c => c.Policy).WithMany().HasForeignKey(c => c.PolicyId).OnDelete(DeleteBehavior.Restrict);
        claim.HasOne<AppUser>().WithMany().HasForeignKey(c => c.AssignedTo).OnDelete(DeleteBehavior.Restrict);
        claim.HasOne<AppUser>().WithMany().HasForeignKey(c => c.RegisteredBy).OnDelete(DeleteBehavior.Restrict);
    }

    private static void ConfigureNotes(EntityTypeBuilder<ClaimNote> note)
    {
        note.Property(n => n.Id).ValueGeneratedNever();
        note.Property(n => n.Body).HasMaxLength(4000);
        note.HasIndex(n => new { n.ClaimId, n.CreatedAt });
        note.HasOne<Claim>().WithMany().HasForeignKey(n => n.ClaimId).OnDelete(DeleteBehavior.Restrict);
        note.HasOne<AppUser>().WithMany().HasForeignKey(n => n.AuthorId).OnDelete(DeleteBehavior.Restrict);
    }

    private static void ConfigurePayments(EntityTypeBuilder<Payment> payment)
    {
        payment.ToTable(t =>
        {
            t.HasCheckConstraint("ck_payments_amount", "amount > 0");
            t.HasCheckConstraint("ck_payments_status", "status IN ('PendingApproval', 'Approved', 'Rejected')");
            t.HasCheckConstraint("ck_payments_not_self_decided", "decided_by <> requested_by");
            t.HasCheckConstraint("ck_payments_decided_at", "(status = 'PendingApproval') = (decided_at IS NULL)");
            t.HasCheckConstraint(
                "ck_payments_decided_by",
                "CASE status WHEN 'PendingApproval' THEN decided_by IS NULL " +
                "WHEN 'Rejected' THEN decided_by IS NOT NULL ELSE true END");
            t.HasCheckConstraint(
                "ck_payments_rejection_reason", "(status = 'Rejected') = (rejection_reason IS NOT NULL)");
        });
        payment.Property(p => p.Id).ValueGeneratedNever();
        payment.Property(p => p.Payee).HasMaxLength(150);
        payment.Property(p => p.Reason).HasMaxLength(500);
        payment.Property(p => p.RejectionReason).HasMaxLength(500);
        payment.HasIndex(p => p.ClaimId);
        payment.HasIndex(p => p.RequestedAt).HasFilter("status = 'PendingApproval'");
        payment.HasIndex(p => new { p.RequestedBy, p.IdempotencyKey }).IsUnique()
            .HasDatabaseName(IdempotencyIndex);
        payment.HasOne(p => p.Claim).WithMany().HasForeignKey(p => p.ClaimId).OnDelete(DeleteBehavior.Restrict);
        payment.HasOne<AppUser>().WithMany().HasForeignKey(p => p.RequestedBy).OnDelete(DeleteBehavior.Restrict);
        payment.HasOne<AppUser>().WithMany().HasForeignKey(p => p.DecidedBy).OnDelete(DeleteBehavior.Restrict);
    }

    private static void ConfigureEvents(EntityTypeBuilder<ClaimEvent> entry)
    {
        entry.Property(e => e.Id).UseIdentityAlwaysColumn();
        entry.Property(e => e.Data).HasColumnType("jsonb").HasConversion(
            data => JsonSerializer.Serialize(data, EventJson),
            json => JsonSerializer.Deserialize<ClaimEventData>(json, EventJson)!);
        entry.HasIndex(e => new { e.ClaimId, e.Id });
        entry.HasOne<Claim>().WithMany().HasForeignKey(e => e.ClaimId).OnDelete(DeleteBehavior.Restrict);
        entry.HasOne<AppUser>().WithMany().HasForeignKey(e => e.ActorId).OnDelete(DeleteBehavior.Restrict);
    }
}
