namespace FraudShield.Domain;

public sealed record RuleHit(string Rule, int Points, string Reason);

public sealed class FraudAssessment
{
    private FraudAssessment() { } // EF Core

    public FraudAssessment(int ruleScore, IReadOnlyList<RuleHit> hits, TransactionStatus decision, string decidedBy,
        int? aiRiskScore, string? aiSummary, DateTimeOffset assessedAt, long elapsedMs)
    {
        RuleScore = ruleScore;
        Hits = [.. hits];
        Decision = decision;
        DecidedBy = decidedBy;
        AiRiskScore = aiRiskScore;
        AiSummary = aiSummary;
        AssessedAt = assessedAt;
        ElapsedMs = elapsedMs;
    }

    public int RuleScore { get; private set; }
    public List<RuleHit> Hits { get; private set; } = [];
    public TransactionStatus Decision { get; private set; }
    /// <summary>"rules", "ai" or the analyst who resolved the review.</summary>
    public string DecidedBy { get; private set; } = default!;
    public int? AiRiskScore { get; private set; }
    public string? AiSummary { get; private set; }
    public DateTimeOffset AssessedAt { get; private set; }
    public long ElapsedMs { get; private set; }
    public string? AnalystNote { get; private set; }
    public DateTimeOffset? ResolvedAt { get; private set; }

    internal void RecordAnalystDecision(string analyst, string note, DateTimeOffset at)
    {
        DecidedBy = analyst;
        AnalystNote = note;
        ResolvedAt = at;
    }
}
