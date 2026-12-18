using FraudShield.Application.Abstractions;
using FraudShield.Application.Rules;
using FraudShield.Domain;
using Microsoft.EntityFrameworkCore;

namespace FraudShield.Application.Assessment;

public sealed class ProfileBuilder(IFraudShieldDb db)
{
    public async Task<CustomerProfile> BuildAsync(Transaction tx, CancellationToken ct)
    {
        var since = tx.CreatedAt.AddDays(-90);
        // Small projection; in production this would come from a feature store / cache.
        var history = await db.Transactions.AsNoTracking()
            .Where(t => t.CustomerId == tx.CustomerId && t.Id != tx.Id && t.Status != TransactionStatus.Declined)
            .Select(t => new { t.Amount, t.DeviceId, t.Country, t.CreatedAt })
            .ToListAsync(ct);

        history = history.Where(h => h.CreatedAt >= since && h.CreatedAt <= tx.CreatedAt).ToList();
        if (history.Count == 0) return CustomerProfile.Empty;

        var avg = history.Average(h => h.Amount);
        var std = (decimal)Math.Sqrt(history.Average(h => Math.Pow((double)(h.Amount - avg), 2)));
        var last = history.MaxBy(h => h.CreatedAt)!;

        return new CustomerProfile(
            history.Count,
            Math.Round(avg, 2),
            Math.Round(std, 2),
            history.Where(h => h.DeviceId is not null).Select(h => h.DeviceId!).ToHashSet(),
            history.Select(h => h.Country).ToHashSet(),
            history.Count(h => tx.CreatedAt - h.CreatedAt <= TimeSpan.FromMinutes(10)),
            last.Country,
            last.CreatedAt);
    }
}
