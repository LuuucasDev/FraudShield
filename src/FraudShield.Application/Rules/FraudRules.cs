using FraudShield.Domain;

namespace FraudShield.Application.Rules;

/// <summary>A single, explainable risk signal. Points are summed and capped at 100.</summary>
public interface IFraudRule
{
    RuleHit? Evaluate(Transaction tx, CustomerProfile profile);
}

public sealed class AmountAnomalyRule : IFraudRule
{
    public RuleHit? Evaluate(Transaction tx, CustomerProfile profile)
    {
        if (!profile.HasHistory) return null;
        if (profile.StdDevAmount > 0)
        {
            var z = (double)((tx.Amount - profile.AverageAmount) / profile.StdDevAmount);
            if (z >= 3) return new(nameof(AmountAnomalyRule), 30, $"Valor {z:0.0} desvios-padrão acima da média do cliente ({profile.AverageAmount:N2}).");
        }
        return tx.Amount >= profile.AverageAmount * 5
            ? new(nameof(AmountAnomalyRule), 25, $"Valor {tx.Amount / profile.AverageAmount:0.0}x maior que a média do cliente ({profile.AverageAmount:N2}).")
            : null;
    }
}

public sealed class FirstTransactionHighAmountRule : IFraudRule
{
    public const decimal Threshold = 3_000m;

    public RuleHit? Evaluate(Transaction tx, CustomerProfile profile) =>
        !profile.HasHistory && tx.Amount >= Threshold
            ? new(nameof(FirstTransactionHighAmountRule), 20, $"Cliente sem histórico realizando transação alta ({tx.Amount:N2}).")
            : null;
}

public sealed class VelocityRule : IFraudRule
{
    public RuleHit? Evaluate(Transaction tx, CustomerProfile profile) => profile.TransactionsLast10Minutes switch
    {
        >= 5 => new(nameof(VelocityRule), 30, $"{profile.TransactionsLast10Minutes} transações nos últimos 10 minutos."),
        >= 3 => new(nameof(VelocityRule), 15, $"{profile.TransactionsLast10Minutes} transações nos últimos 10 minutos."),
        _ => null,
    };
}

public sealed class NewDeviceRule : IFraudRule
{
    public RuleHit? Evaluate(Transaction tx, CustomerProfile profile) =>
        profile.HasHistory && tx.DeviceId is not null && !profile.KnownDevices.Contains(tx.DeviceId)
            ? new(nameof(NewDeviceRule), 15, "Dispositivo nunca usado por este cliente.")
            : null;
}

public sealed class NewCountryRule : IFraudRule
{
    public RuleHit? Evaluate(Transaction tx, CustomerProfile profile) =>
        profile.HasHistory && !profile.KnownCountries.Contains(tx.Country)
            ? new(nameof(NewCountryRule), 15, $"Primeira transação do cliente no país {tx.Country}.")
            : null;
}

/// <summary>Two transactions from different countries too close in time to be physically possible.</summary>
public sealed class ImpossibleTravelRule : IFraudRule
{
    public static readonly TimeSpan Window = TimeSpan.FromHours(2);

    public RuleHit? Evaluate(Transaction tx, CustomerProfile profile) =>
        profile.LastCountry is not null && profile.LastTransactionAt is not null
        && profile.LastCountry != tx.Country && tx.CreatedAt - profile.LastTransactionAt.Value < Window
            ? new(nameof(ImpossibleTravelRule), 35, $"Transação em {tx.Country} {(tx.CreatedAt - profile.LastTransactionAt.Value).TotalMinutes:0} min após uma em {profile.LastCountry}.")
            : null;
}

public sealed class HighRiskMerchantRule : IFraudRule
{
    // ISO 18245 MCCs frequently associated with fraud and money laundering
    private static readonly Dictionary<string, string> Categories = new()
    {
        ["7995"] = "apostas",
        ["6051"] = "criptoativos / quasi-cash",
        ["4829"] = "transferência de dinheiro",
        ["5967"] = "marketing direto",
    };

    public RuleHit? Evaluate(Transaction tx, CustomerProfile profile) =>
        Categories.TryGetValue(tx.MerchantCategory, out var name)
            ? new(nameof(HighRiskMerchantRule), 20, $"Estabelecimento de categoria de alto risco: {name} (MCC {tx.MerchantCategory}).")
            : null;
}
