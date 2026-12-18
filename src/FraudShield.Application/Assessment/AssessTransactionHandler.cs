using System.Diagnostics;
using FraudShield.Application.Abstractions;
using FraudShield.Application.Rules;
using FraudShield.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FraudShield.Application.Assessment;

public sealed partial class AssessTransactionHandler(
    IFraudShieldDb db,
    ProfileBuilder profiles,
    IEnumerable<IFraudRule> rules,
    IFraudAnalyst analyst,
    DecisionPolicy policy,
    TimeProvider clock,
    ILogger<AssessTransactionHandler> logger)
{
    public async Task HandleAsync(TransactionReceived message, CancellationToken ct)
    {
        var tx = await db.Transactions.FirstOrDefaultAsync(t => t.Id == message.TransactionId, ct);
        if (tx is null || tx.Status != TransactionStatus.Pending) return; // idempotent consumer: redeliveries are ignored

        var sw = Stopwatch.StartNew();
        var profile = await profiles.BuildAsync(tx, ct);
        var hits = rules.Select(r => r.Evaluate(tx, profile)).OfType<RuleHit>().ToList();
        var score = Math.Min(100, hits.Sum(h => h.Points));

        FraudAssessment assessment;
        if (!policy.NeedsAi(score))
        {
            assessment = new(score, hits, policy.ByRules(score), "rules", null, null, clock.GetUtcNow(), sw.ElapsedMilliseconds);
        }
        else
        {
            var ai = await analyst.AnalyzeAsync(tx, profile, score, hits, ct);
            assessment = new(score, hits, policy.ByAi(ai), analyst.Name, Math.Clamp(ai.RiskScore, 0, 100), ai.Summary, clock.GetUtcNow(), sw.ElapsedMilliseconds);
        }

        tx.ApplyAssessment(assessment);
        await db.SaveChangesAsync(ct);
        LogAssessed(logger, tx.Id, score, assessment.Decision, assessment.DecidedBy, sw.ElapsedMilliseconds);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Transaction {Id} scored {Score} -> {Decision} by {DecidedBy} in {Elapsed} ms")]
    private static partial void LogAssessed(ILogger logger, Guid id, int score, TransactionStatus decision, string decidedBy, long elapsed);
}
