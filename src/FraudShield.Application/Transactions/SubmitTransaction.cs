using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FraudShield.Application.Abstractions;
using FraudShield.Domain;
using Microsoft.EntityFrameworkCore;

namespace FraudShield.Application.Transactions;

public sealed record SubmitTransactionRequest(
    string CustomerId,
    decimal Amount,
    string Currency,
    Channel Channel,
    string MerchantId,
    string MerchantCategory,
    string Country,
    string? DeviceId,
    string? IpAddress);

public enum SubmitOutcome
{
    Created,
    Replayed,
    KeyConflict,
}

public sealed class SubmitTransactionHandler(IFraudShieldDb db, TimeProvider clock)
{
    /// <summary>
    /// Stores the transaction and its outbox event atomically. A retry with the same
    /// Idempotency-Key returns the original transaction instead of creating a new one.
    /// </summary>
    public async Task<(SubmitOutcome Outcome, Guid TransactionId)> HandleAsync(SubmitTransactionRequest request, string idempotencyKey, CancellationToken ct)
    {
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(request))));
        var existing = await db.IdempotencyKeys.AsNoTracking().FirstOrDefaultAsync(k => k.Key == idempotencyKey, ct);
        if (existing is not null)
            return existing.RequestHash == hash ? (SubmitOutcome.Replayed, existing.TransactionId) : (SubmitOutcome.KeyConflict, existing.TransactionId);

        var now = clock.GetUtcNow();
        var tx = new Transaction(Guid.CreateVersion7(), request.CustomerId, request.Amount, request.Currency.ToUpperInvariant(), request.Channel,
            request.MerchantId, request.MerchantCategory, request.Country.ToUpperInvariant(), request.DeviceId, request.IpAddress, now);

        db.Transactions.Add(tx);
        db.IdempotencyKeys.Add(new IdempotencyRecord(idempotencyKey, hash, tx.Id, now));
        db.Outbox.Add(new OutboxMessage(Guid.CreateVersion7(), nameof(TransactionReceived), JsonSerializer.Serialize(new TransactionReceived(tx.Id)), now));

        try
        {
            await db.SaveChangesAsync(ct); // single DB transaction: business data + event
        }
        catch (DbUpdateException)
        {
            // Two concurrent requests with the same key: the unique index lets only one win.
            var winner = await db.IdempotencyKeys.AsNoTracking().FirstAsync(k => k.Key == idempotencyKey, ct);
            return (SubmitOutcome.Replayed, winner.TransactionId);
        }
        return (SubmitOutcome.Created, tx.Id);
    }
}
