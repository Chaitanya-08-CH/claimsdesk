using ClaimsDesk.Api.Data;
using ClaimsDesk.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace ClaimsDesk.Api.Features.Claims;

public static class ClaimLock
{
    /// <summary>
    /// Loads a claim and holds its row until the transaction ends. Everything that reads payment
    /// totals and then writes goes through here, so two requests can't both pass the same check.
    /// </summary>
    public static async Task<Claim?> LockClaimAsync(
        this AppDbContext db, Guid claimId, CancellationToken cancellationToken)
    {
        if (db.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Start a transaction before locking a claim.");
        }

        var claims = await db.Claims
            .FromSql($"SELECT *, xmin FROM claims WHERE id = {claimId} FOR UPDATE")
            .ToListAsync(cancellationToken);
        return claims.SingleOrDefault();
    }

    public static async Task<PaymentTotals> GetPaymentTotalsAsync(
        this AppDbContext db, Guid claimId, CancellationToken cancellationToken) =>
        PaymentTotals.Of(await db.Payments.AsNoTracking()
            .Where(p => p.ClaimId == claimId).ToListAsync(cancellationToken));
}
