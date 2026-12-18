using FraudShield.Application.Abstractions;
using FraudShield.Application.Transactions;
using FraudShield.Domain;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FraudShield.Api.Endpoints;

public static class TransactionEndpoints
{
    public sealed record TransactionView(
        Guid Id, string CustomerId, decimal Amount, string Currency, Channel Channel, string Country,
        TransactionStatus Status, DateTimeOffset CreatedAt, AssessmentView? Assessment);

    public sealed record AssessmentView(
        int RuleScore, IReadOnlyList<RuleHit> Signals, string DecidedBy, int? AiRiskScore, string? AiSummary,
        long ElapsedMs, string? AnalystNote);

    public static TransactionView ToView(Transaction t) => new(t.Id, t.CustomerId, t.Amount, t.Currency, t.Channel, t.Country, t.Status, t.CreatedAt,
        t.Assessment is null ? null : new(t.Assessment.RuleScore, t.Assessment.Hits, t.Assessment.DecidedBy, t.Assessment.AiRiskScore,
            t.Assessment.AiSummary, t.Assessment.ElapsedMs, t.Assessment.AnalystNote));

    public static IEndpointRouteBuilder MapTransactionEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/transactions").WithTags("Transactions");

        group.MapPost("/", SubmitAsync)
            .WithSummary("Submits a transaction for fraud assessment (asynchronous, idempotent).")
            .WithDescription("Returns 202 immediately. Poll GET /transactions/{id} for the decision. Send the same Idempotency-Key to retry safely.");

        group.MapGet("/{id:guid}", GetAsync).WithSummary("Gets a transaction and its fraud assessment.");

        group.MapGet("/stats", StatsAsync).WithSummary("Decision breakdown: how much the AI is used and how fast decisions are.");

        return app;
    }

    private static async Task<Results<Accepted<TransactionView>, Ok<TransactionView>, ProblemHttpResult, ValidationProblem>> SubmitAsync(
        SubmitTransactionRequest request, [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
        SubmitTransactionHandler handler, IFraudShieldDb db, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(idempotencyKey) || idempotencyKey.Length > 128)
            return TypedResults.Problem("The Idempotency-Key header is required (max 128 chars).", statusCode: StatusCodes.Status400BadRequest);

        var errors = Validate(request);
        if (errors.Count > 0) return TypedResults.ValidationProblem(errors);

        var (outcome, id) = await handler.HandleAsync(request, idempotencyKey, ct);
        if (outcome == SubmitOutcome.KeyConflict)
            return TypedResults.Problem("This Idempotency-Key was already used with a different payload.", statusCode: StatusCodes.Status409Conflict);

        var tx = await db.Transactions.AsNoTracking().FirstAsync(t => t.Id == id, ct);
        return outcome == SubmitOutcome.Created
            ? TypedResults.Accepted($"/api/v1/transactions/{id}", ToView(tx))
            : TypedResults.Ok(ToView(tx));
    }

    private static Dictionary<string, string[]> Validate(SubmitTransactionRequest r)
    {
        var errors = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(r.CustomerId)) errors["customerId"] = ["Required."];
        if (r.Amount <= 0 || r.Amount > 1_000_000) errors["amount"] = ["Must be between 0.01 and 1,000,000."];
        if (r.Currency?.Length != 3) errors["currency"] = ["ISO 4217 code, e.g. BRL."];
        if (r.Country?.Length != 2) errors["country"] = ["ISO 3166-1 alpha-2 code, e.g. BR."];
        if (r.MerchantCategory?.Length != 4 || !r.MerchantCategory.All(char.IsAsciiDigit)) errors["merchantCategory"] = ["4-digit MCC."];
        if (string.IsNullOrWhiteSpace(r.MerchantId)) errors["merchantId"] = ["Required."];
        return errors;
    }

    private static async Task<Results<Ok<TransactionView>, NotFound>> GetAsync(Guid id, IFraudShieldDb db, CancellationToken ct)
    {
        var tx = await db.Transactions.AsNoTracking().FirstOrDefaultAsync(t => t.Id == id, ct);
        return tx is null ? TypedResults.NotFound() : TypedResults.Ok(ToView(tx));
    }

    public sealed record Stats(int Total, IReadOnlyDictionary<string, int> ByStatus, IReadOnlyDictionary<string, int> ByDecider, double AiUsageRate, double AvgDecisionMs);

    private static async Task<Ok<Stats>> StatsAsync(IFraudShieldDb db, CancellationToken ct)
    {
        var rows = await db.Transactions.AsNoTracking()
            .Select(t => new { t.Status, DecidedBy = t.Assessment == null ? null : t.Assessment.DecidedBy, Ms = t.Assessment == null ? (long?)null : t.Assessment.ElapsedMs })
            .ToListAsync(ct);
        var assessed = rows.Where(r => r.DecidedBy is not null).ToList();
        return TypedResults.Ok(new Stats(
            rows.Count,
            rows.GroupBy(r => r.Status.ToString()).ToDictionary(g => g.Key, g => g.Count()),
            assessed.GroupBy(r => r.DecidedBy!.StartsWith("ai:", StringComparison.Ordinal) ? "ai" : r.DecidedBy == "rules" ? "rules" : "analyst").ToDictionary(g => g.Key, g => g.Count()),
            assessed.Count == 0 ? 0 : Math.Round(assessed.Count(r => r.DecidedBy!.StartsWith("ai:", StringComparison.Ordinal)) / (double)assessed.Count, 3),
            assessed.Count == 0 ? 0 : Math.Round(assessed.Average(r => r.Ms ?? 0), 1)));
    }
}
