using FraudShield.Application.Abstractions;
using FraudShield.Domain;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace FraudShield.Api.Endpoints;

/// <summary>Human-in-the-loop queue: the AI escalates, analysts decide.</summary>
public static class ReviewEndpoints
{
    public sealed record ReviewDecision(bool Approve, string Analyst, string Note);

    public static IEndpointRouteBuilder MapReviewEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/reviews").WithTags("Analyst review");

        group.MapGet("/", async (IFraudShieldDb db, CancellationToken ct) =>
        {
            var items = await db.Transactions.AsNoTracking().Where(t => t.Status == TransactionStatus.UnderReview).ToListAsync(ct);
            return TypedResults.Ok(items.OrderByDescending(t => t.Assessment!.AiRiskScore).Select(TransactionEndpoints.ToView).ToList());
        }).WithSummary("Transactions waiting for an analyst, riskiest first.");

        group.MapPost("/{id:guid}/decision", DecideAsync).WithSummary("Analyst approves or declines a transaction under review.");
        return app;
    }

    private static async Task<Results<Ok<TransactionEndpoints.TransactionView>, NotFound, ProblemHttpResult>> DecideAsync(
        Guid id, ReviewDecision decision, IFraudShieldDb db, TimeProvider clock, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(decision.Analyst) || string.IsNullOrWhiteSpace(decision.Note))
            return TypedResults.Problem("Analyst and note are required for the audit trail.", statusCode: StatusCodes.Status400BadRequest);

        var tx = await db.Transactions.FirstOrDefaultAsync(t => t.Id == id, ct);
        if (tx is null) return TypedResults.NotFound();
        try
        {
            tx.Resolve(decision.Approve, decision.Analyst, decision.Note, clock.GetUtcNow());
        }
        catch (InvalidOperationException ex)
        {
            return TypedResults.Problem(ex.Message, statusCode: StatusCodes.Status409Conflict);
        }
        await db.SaveChangesAsync(ct);
        return TypedResults.Ok(TransactionEndpoints.ToView(tx));
    }
}
