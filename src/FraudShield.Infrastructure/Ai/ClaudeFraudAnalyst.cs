using FraudShield.Application.Assessment;
using FraudShield.Application.Rules;
using FraudShield.Domain;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;

namespace FraudShield.Infrastructure.Ai;

public sealed partial class ClaudeFraudAnalyst(IChatClient chat, ILogger<ClaudeFraudAnalyst> logger) : IFraudAnalyst
{
    public string Name => "ai:claude";

    public async Task<AiAnalysis> AnalyzeAsync(Transaction tx, CustomerProfile profile, int ruleScore, IReadOnlyList<RuleHit> hits, CancellationToken ct)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(20)); // the payment flow cannot wait forever
            var response = await chat.GetResponseAsync<AiAnalysis>(
                [new(ChatRole.System, AnalystPrompt.System), new(ChatRole.User, AnalystPrompt.Build(tx, profile, ruleScore, hits))],
                new ChatOptions { Temperature = 0 }, cancellationToken: timeout.Token);
            return response.Result;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            // Fail safe: if the model is unavailable the case goes to a human, never auto-approved.
            LogFailure(logger, tx.Id, ex);
            return new AiAnalysis(ruleScore, "Análise de IA indisponível; encaminhado para revisão humana.", hits.Select(h => h.Reason).ToList(), "review");
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Claude analysis failed for {Id}; routing to human review")]
    private static partial void LogFailure(ILogger logger, Guid id, Exception ex);
}
