using FraudShield.Domain;

namespace FraudShield.Application.Assessment;

/// <summary>
/// Thresholds that route a transaction. Clear cases are decided by rules in microseconds;
/// only the gray zone pays the latency and cost of an LLM call. The AI can approve low-risk
/// transactions, but it can never decline on its own: high AI risk sends the case to a human.
/// </summary>
public sealed class DecisionPolicy
{
    public int ApproveBelow { get; init; } = 30;
    public int DeclineFrom { get; init; } = 80;
    public int AiApproveBelow { get; init; } = 40;

    public bool NeedsAi(int ruleScore) => ruleScore >= ApproveBelow && ruleScore < DeclineFrom;

    public TransactionStatus ByRules(int ruleScore) =>
        ruleScore < ApproveBelow ? TransactionStatus.Approved : TransactionStatus.Declined;

    public TransactionStatus ByAi(AiAnalysis analysis) =>
        Math.Clamp(analysis.RiskScore, 0, 100) < AiApproveBelow && analysis.RecommendedAction == "approve"
            ? TransactionStatus.Approved
            : TransactionStatus.UnderReview;
}
