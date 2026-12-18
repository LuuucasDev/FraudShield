using System.Threading.Channels;
using FraudShield.Application.Abstractions;
using FraudShield.Application.Assessment;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace FraudShield.Infrastructure.Messaging;

/// <summary>Single-process bus for local development and tests (no broker required).</summary>
public sealed class InMemoryMessageBus : IMessageBus
{
    private readonly Channel<TransactionReceived> _channel = Channel.CreateUnbounded<TransactionReceived>();

    public ChannelReader<TransactionReceived> Reader => _channel.Reader;

    public Task PublishAsync(TransactionReceived message, CancellationToken cancellationToken) =>
        _channel.Writer.WriteAsync(message, cancellationToken).AsTask();
}

public sealed partial class InMemoryConsumer(InMemoryMessageBus bus, IServiceScopeFactory scopes, ILogger<InMemoryConsumer> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var message in bus.Reader.ReadAllAsync(stoppingToken))
        {
            try
            {
                using var scope = scopes.CreateScope();
                await scope.ServiceProvider.GetRequiredService<AssessTransactionHandler>().HandleAsync(message, stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogFailure(logger, message.TransactionId, ex);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Failed to assess transaction {Id}")]
    private static partial void LogFailure(ILogger logger, Guid id, Exception ex);
}
