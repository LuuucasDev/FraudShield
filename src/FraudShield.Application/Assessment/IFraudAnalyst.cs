using System.ComponentModel;
using FraudShield.Application.Rules;
using FraudShield.Domain;

namespace FraudShield.Application.Assessment;

[Description("Análise de risco de fraude de uma transação financeira.")]
public sealed record AiAnalysis(
    [property: Description("Risco de fraude de 0 (seguro) a 100 (fraude quase certa).")] int RiskScore,
    [property: Description("Resumo de 1 a 3 frases, para um analista humano, explicando o raciocínio.")] string Summary,
    [property: Description("Sinais que mais pesaram, em ordem de importância.")] IReadOnlyList<string> KeySignals,
    [property: Description("Ação recomendada: 'approve', 'review' ou 'decline'.")] string RecommendedAction);

/// <summary>Second opinion for gray-zone transactions. Implementations: Claude and a deterministic demo analyst.</summary>
public interface IFraudAnalyst
{
    string Name { get; }
    Task<AiAnalysis> AnalyzeAsync(Transaction tx, CustomerProfile profile, int ruleScore, IReadOnlyList<RuleHit> hits, CancellationToken ct);
}
