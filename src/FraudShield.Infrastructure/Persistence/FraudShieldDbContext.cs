using System.Text.Json;
using FraudShield.Application.Abstractions;
using FraudShield.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace FraudShield.Infrastructure.Persistence;

public sealed class FraudShieldDbContext(DbContextOptions<FraudShieldDbContext> options) : DbContext(options), IFraudShieldDb
{
    public DbSet<Transaction> Transactions => Set<Transaction>();
    public DbSet<OutboxMessage> Outbox => Set<OutboxMessage>();
    public DbSet<IdempotencyRecord> IdempotencyKeys => Set<IdempotencyRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Transaction>(e =>
        {
            e.ToTable("transactions");
            e.HasKey(t => t.Id);
            e.Property(t => t.CustomerId).HasMaxLength(64);
            e.Property(t => t.Amount).HasPrecision(18, 2);
            e.Property(t => t.Currency).HasMaxLength(3);
            e.Property(t => t.Country).HasMaxLength(2);
            e.Property(t => t.MerchantId).HasMaxLength(64);
            e.Property(t => t.MerchantCategory).HasMaxLength(4);
            e.Property(t => t.Status).HasConversion<string>().HasMaxLength(16);
            e.Property(t => t.Channel).HasConversion<string>().HasMaxLength(16);
            e.HasIndex(t => new { t.CustomerId, t.CreatedAt });
            e.HasIndex(t => t.Status);

            e.OwnsOne(t => t.Assessment, a =>
            {
                a.ToTable("assessments");
                a.Property(x => x.Decision).HasConversion<string>().HasMaxLength(16);
                a.Property(x => x.DecidedBy).HasMaxLength(64);
                a.Property(x => x.AiSummary).HasMaxLength(2000);
                a.Property(x => x.Hits)
                    .HasConversion(
                        v => JsonSerializer.Serialize(v, JsonSerializerOptions.Web),
                        v => JsonSerializer.Deserialize<List<RuleHit>>(v, JsonSerializerOptions.Web) ?? new List<RuleHit>(),
                        new ValueComparer<List<RuleHit>>((x, y) => x!.SequenceEqual(y!), v => v.Aggregate(0, (h, i) => HashCode.Combine(h, i.GetHashCode())), v => v.ToList()));
            });
        });

        modelBuilder.Entity<OutboxMessage>(e =>
        {
            e.ToTable("outbox");
            e.HasKey(o => o.Id);
            e.Property(o => o.Type).HasMaxLength(128);
            e.HasIndex(o => o.ProcessedAt);
        });

        modelBuilder.Entity<IdempotencyRecord>(e =>
        {
            e.ToTable("idempotency_keys");
            e.HasKey(k => k.Key);
            e.Property(k => k.Key).HasMaxLength(128);
            e.Property(k => k.RequestHash).HasMaxLength(64);
        });
    }
}
