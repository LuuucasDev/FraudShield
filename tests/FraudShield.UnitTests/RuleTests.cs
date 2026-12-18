using FraudShield.Application.Rules;
using static FraudShield.UnitTests.TestData;

namespace FraudShield.UnitTests;

public class RuleTests
{
    [Fact]
    public void Amount_far_above_customer_baseline_is_flagged() =>
        new AmountAnomalyRule().Evaluate(Tx(amount: 500), Profile(avg: 100, std: 20))!.Points.Should().Be(30);

    [Fact]
    public void Normal_amount_is_not_flagged() =>
        new AmountAnomalyRule().Evaluate(Tx(amount: 130), Profile(avg: 100, std: 20)).Should().BeNull();

    [Fact]
    public void Customer_without_history_is_not_judged_by_anomaly_but_by_first_transaction_rule()
    {
        new AmountAnomalyRule().Evaluate(Tx(amount: 5000), CustomerProfile.Empty).Should().BeNull();
        new FirstTransactionHighAmountRule().Evaluate(Tx(amount: 5000), CustomerProfile.Empty).Should().NotBeNull();
    }

    [Theory]
    [InlineData(2, 0)]
    [InlineData(3, 15)]
    [InlineData(6, 30)]
    public void Velocity_scales_with_burst_size(int last10, int points) =>
        (new VelocityRule().Evaluate(Tx(), Profile(last10: last10))?.Points ?? 0).Should().Be(points);

    [Fact]
    public void New_device_and_new_country_are_flagged_only_for_customers_with_history()
    {
        new NewDeviceRule().Evaluate(Tx(device: "dev-9"), Profile()).Should().NotBeNull();
        new NewDeviceRule().Evaluate(Tx(device: "dev-9"), CustomerProfile.Empty).Should().BeNull();
        new NewCountryRule().Evaluate(Tx(country: "US"), Profile()).Should().NotBeNull();
    }

    [Fact]
    public void Impossible_travel_requires_different_country_within_two_hours()
    {
        new ImpossibleTravelRule().Evaluate(Tx(country: "PT"), Profile(lastCountry: "BR", lastAt: Now.AddMinutes(-40)))!.Points.Should().Be(35);
        new ImpossibleTravelRule().Evaluate(Tx(country: "PT"), Profile(lastCountry: "BR", lastAt: Now.AddHours(-10))).Should().BeNull();
        new ImpossibleTravelRule().Evaluate(Tx(country: "BR"), Profile(lastCountry: "BR", lastAt: Now.AddMinutes(-5))).Should().BeNull();
    }

    [Fact]
    public void High_risk_merchant_category_is_flagged() =>
        new HighRiskMerchantRule().Evaluate(Tx(mcc: "7995"), Profile())!.Reason.Should().Contain("apostas");
}
