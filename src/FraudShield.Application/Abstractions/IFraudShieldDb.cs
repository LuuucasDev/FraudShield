using FraudShield.Domain;
using Microsoft.EntityFrameworkCore;

namespace FraudShield.Application.Abstractions;

public interface IFraudShieldDb
{
    DbSet<Transaction> Transactions { get; }
    DbSet<OutboxMessage> Outbox { get; }
    DbSet<IdempotencyRecord> IdempotencyKeys { get; }
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
