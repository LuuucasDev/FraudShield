namespace FraudShield.Application.Rules;

/// <summary>Behavioural baseline built from the customer's recent history (last 90 days).</summary>
public sealed record CustomerProfile(
    int TransactionCount,
    decimal AverageAmount,
    decimal StdDevAmount,
    IReadOnlySet<string> KnownDevices,
    IReadOnlySet<string> KnownCountries,
    int TransactionsLast10Minutes,
    string? LastCountry,
    DateTimeOffset? LastTransactionAt)
{
    public static CustomerProfile Empty { get; } = new(0, 0, 0, new HashSet<string>(), new HashSet<string>(), 0, null, null);

    public bool HasHistory => TransactionCount >= 3;
}
