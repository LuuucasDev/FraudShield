using FraudShield.Application.Rules;
using FraudShield.Domain;

namespace FraudShield.UnitTests;

internal static class TestData
{
    public static readonly DateTimeOffset Now = new(2026, 12, 1, 15, 0, 0, TimeSpan.Zero);

    public static Transaction Tx(decimal amount = 100m, string country = "BR", string? device = "dev-1", string mcc = "5411",
        string customer = "c-1", DateTimeOffset? at = null) =>
        new(Guid.CreateVersion7(), customer, amount, "BRL", Channel.Card, "m-1", mcc, country, device, "10.0.0.1", at ?? Now);

    public static CustomerProfile Profile(int count = 20, decimal avg = 100, decimal std = 20, int last10 = 0,
        string lastCountry = "BR", DateTimeOffset? lastAt = null) =>
        new(count, avg, std, new HashSet<string> { "dev-1" }, new HashSet<string> { "BR" }, last10, lastCountry, lastAt ?? Now.AddDays(-1));
}
