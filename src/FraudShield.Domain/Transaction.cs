using System.Text.Json.Serialization;

namespace FraudShield.Domain;

[JsonConverter(typeof(JsonStringEnumConverter<TransactionStatus>))]
public enum TransactionStatus
{
    /// <summary>Received and waiting for the scoring worker.</summary>
    Pending,
    Approved,
    /// <summary>Held for a human analyst.</summary>
    UnderReview,
    Declined,
}

[JsonConverter(typeof(JsonStringEnumConverter<Channel>))]
public enum Channel
{
    Card,
    Pix,
    Boleto,
}

public sealed class Transaction
{
    private Transaction() { } // EF Core

    public Transaction(Guid id, string customerId, decimal amount, string currency, Channel channel, string merchantId,
        string merchantCategory, string country, string? deviceId, string? ipAddress, DateTimeOffset createdAt)
    {
        if (amount <= 0) throw new ArgumentOutOfRangeException(nameof(amount), "Amount must be positive.");
        Id = id;
        CustomerId = customerId;
        Amount = amount;
        Currency = currency;
        Channel = channel;
        MerchantId = merchantId;
        MerchantCategory = merchantCategory;
        Country = country;
        DeviceId = deviceId;
        IpAddress = ipAddress;
        CreatedAt = createdAt;
        Status = TransactionStatus.Pending;
    }

    public Guid Id { get; private set; }
    public string CustomerId { get; private set; } = default!;
    public decimal Amount { get; private set; }
    public string Currency { get; private set; } = default!;
    public Channel Channel { get; private set; }
    public string MerchantId { get; private set; } = default!;
    public string MerchantCategory { get; private set; } = default!;
    public string Country { get; private set; } = default!;
    public string? DeviceId { get; private set; }
    public string? IpAddress { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public TransactionStatus Status { get; private set; }
    public FraudAssessment? Assessment { get; private set; }

    public void ApplyAssessment(FraudAssessment assessment)
    {
        if (Status != TransactionStatus.Pending)
            throw new InvalidOperationException($"Transaction {Id} was already assessed ({Status}).");
        Assessment = assessment;
        Status = assessment.Decision;
    }

    /// <summary>A human analyst resolves a transaction held for review.</summary>
    public void Resolve(bool approve, string analyst, string note, DateTimeOffset at)
    {
        if (Status != TransactionStatus.UnderReview)
            throw new InvalidOperationException("Only transactions under review can be resolved by an analyst.");
        Status = approve ? TransactionStatus.Approved : TransactionStatus.Declined;
        Assessment!.RecordAnalystDecision(analyst, note, at);
    }
}
