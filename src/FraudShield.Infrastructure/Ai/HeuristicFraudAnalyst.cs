using FraudShield.Application.Assessment;
using FraudShield.Application.Rules;
using FraudShield.Domain;

namespace FraudShield.Infrastructure.Ai;

/// <summary>Deterministic analyst for demo mode (no API key): combinations of signals raise the risk.</summary>
public sealed class HeuristicFraudAnalyst : IFraudAnalyst
{
    public string Name => "ai:heuristic";

    public Task<AiAnalysis> AnalyzeAsync(Transaction tx, CustomerProfile profile, int ruleScore, IReadOnlyList<RuleHit> hits, CancellationToken ct)
    {
        var risk = Math.Min(100, ruleScore + (hits.Count >= 2 ? 15 : -10));
        var action = risk < 40 ? "approve" : risk >= 70 ? "decline" : "review";
        var summary = hits.Count switch
        {
            0 => "Nenhum sinal relevante.",
            1 => $"Sinal isolado ({hits[0].Rule}); comum em clientes legítimos.",
            _ => $"{hits.Count} sinais combinados ({string.Join(", ", hits.Select(h => h.Rule))}) aumentam o risco.",
        };
        return Task.FromResult(new AiAnalysis(risk, summary, hits.Select(h => h.Reason).ToList(), action));
    }
}
