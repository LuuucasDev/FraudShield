using FraudShield.Application.Abstractions;
using FraudShield.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System.Text.Json;

namespace FraudShield.Infrastructure.Messaging;

/// <summary>
/// Relays outbox rows to the message bus. Guarantees at-least-once delivery even if the
/// broker is down when the transaction is saved; consumers are idempotent.
/// </summary>
public sealed partial class OutboxPublisher(IServiceScopeFactory scopes, IMessageBus bus, TimeProvider clock, ILogger<OutboxPublisher> logger) : BackgroundService
{
    public const int BatchSize = 50;
    public const int MaxAttempts = 10;
    public static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(500);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var published = await PublishBatchAsync(stoppingToken);
                if (published == 0) await Task.Delay(PollInterval, clock, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
            catch (Exception ex)
            {
                LogFailure(logger, ex);
                await Task.Delay(TimeSpan.FromSeconds(5), clock, stoppingToken);
            }
        }
    }

    public async Task<int> PublishBatchAsync(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<FraudShieldDbContext>();
        // Guid v7 ids are time-ordered, so ordering by id preserves publication order.
        var batch = await db.Outbox.Where(o => o.ProcessedAt == null && o.Attempts < MaxAttempts)
            .OrderBy(o => o.Id).Take(BatchSize).ToListAsync(ct);

        foreach (var message in batch)
        {
            try
            {
                var evt = JsonSerializer.Deserialize<TransactionReceived>(message.Payload)!;
                await bus.PublishAsync(evt, ct);
                message.MarkProcessed(clock.GetUtcNow());
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                message.MarkFailed(ex.Message);
            }
        }
        await db.SaveChangesAsync(ct);
        return batch.Count;
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Outbox relay failed")]
    private static partial void LogFailure(ILogger logger, Exception ex);
}
