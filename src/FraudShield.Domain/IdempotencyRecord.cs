namespace FraudShield.Domain;

/// <summary>Maps a client Idempotency-Key to the transaction it created, so retries never double-charge.</summary>
public sealed class IdempotencyRecord
{
    private IdempotencyRecord() { } // EF Core

    public IdempotencyRecord(string key, string requestHash, Guid transactionId, DateTimeOffset createdAt)
    {
        Key = key;
        RequestHash = requestHash;
        TransactionId = transactionId;
        CreatedAt = createdAt;
    }

    public string Key { get; private set; } = default!;
    public string RequestHash { get; private set; } = default!;
    public Guid TransactionId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
}
