using FraudShield.Application.Assessment;
using FraudShield.Domain;

namespace FraudShield.UnitTests;

public class DecisionPolicyTests
{
    private readonly DecisionPolicy _policy = new();

    [Theory]
    [InlineData(0, false)]
    [InlineData(29, false)]
    [InlineData(30, true)]
    [InlineData(79, true)]
    [InlineData(80, false)]
    public void Only_the_gray_zone_is_sent_to_the_ai(int score, bool needsAi) => _policy.NeedsAi(score).Should().Be(needsAi);

    [Fact]
    public void Clear_cases_are_decided_by_rules()
    {
        _policy.ByRules(10).Should().Be(TransactionStatus.Approved);
        _policy.ByRules(95).Should().Be(TransactionStatus.Declined);
    }

    [Fact]
    public void Ai_can_approve_low_risk_but_never_declines_on_its_own()
    {
        _policy.ByAi(new AiAnalysis(20, "ok", [], "approve")).Should().Be(TransactionStatus.Approved);
        _policy.ByAi(new AiAnalysis(95, "fraude", [], "decline")).Should().Be(TransactionStatus.UnderReview);
        _policy.ByAi(new AiAnalysis(20, "?", [], "review")).Should().Be(TransactionStatus.UnderReview);
    }

    [Fact]
    public void Out_of_range_ai_scores_are_clamped() =>
        _policy.ByAi(new AiAnalysis(-50, "x", [], "approve")).Should().Be(TransactionStatus.Approved);
}
