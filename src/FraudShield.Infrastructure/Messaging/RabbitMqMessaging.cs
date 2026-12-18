using System.Text.Json;
using FraudShield.Application.Abstractions;
using FraudShield.Application.Assessment;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace FraudShield.Infrastructure.Messaging;

public sealed class RabbitMqOptions
{
    public const string Section = "RabbitMq";
    public string ConnectionString { get; set; } = "amqp://guest:guest@localhost:5672";
    public string Exchange { get; set; } = "fraudshield";
    public string Queue { get; set; } = "fraudshield.assessments";
    public ushort Prefetch { get; set; } = 16;
}

/// <summary>Shared connection + topology: a direct exchange, a work queue and a dead-letter queue.</summary>
public sealed class RabbitMqConnection(IOptions<RabbitMqOptions> options) : IAsyncDisposable
{
    private readonly SemaphoreSlim _lock = new(1, 1);
    private IConnection? _connection;

    public RabbitMqOptions Options => options.Value;

    public async Task<IConnection> GetAsync(CancellationToken ct)
    {
        if (_connection is { IsOpen: true }) return _connection;
        await _lock.WaitAsync(ct);
        try
        {
            if (_connection is { IsOpen: true }) return _connection;
            var factory = new ConnectionFactory { Uri = new Uri(Options.ConnectionString), ClientProvidedName = "fraudshield" };
            _connection = await factory.CreateConnectionAsync(ct);
            await using var channel = await _connection.CreateChannelAsync(cancellationToken: ct);
            await channel.ExchangeDeclareAsync(Options.Exchange, ExchangeType.Direct, durable: true, cancellationToken: ct);
            await channel.QueueDeclareAsync($"{Options.Queue}.dlq", durable: true, exclusive: false, autoDelete: false, cancellationToken: ct);
            await channel.QueueDeclareAsync(Options.Queue, durable: true, exclusive: false, autoDelete: false,
                arguments: new Dictionary<string, object?>
                {
                    ["x-dead-letter-exchange"] = "",
                    ["x-dead-letter-routing-key"] = $"{Options.Queue}.dlq",
                }, cancellationToken: ct);
            await channel.QueueBindAsync(Options.Queue, Options.Exchange, nameof(TransactionReceived), cancellationToken: ct);
            return _connection;
        }
        finally
        {
            _lock.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_connection is not null) await _connection.DisposeAsync();
        _lock.Dispose();
    }
}

public sealed class RabbitMqMessageBus(RabbitMqConnection connection) : IMessageBus
{
    public async Task PublishAsync(TransactionReceived message, CancellationToken cancellationToken)
    {
        var conn = await connection.GetAsync(cancellationToken);
        // Publisher confirms: the broker acknowledges before the outbox row is marked as processed.
        await using var channel = await conn.CreateChannelAsync(new CreateChannelOptions(publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true), cancellationToken);
        var props = new BasicProperties { Persistent = true, MessageId = message.TransactionId.ToString(), ContentType = "application/json" };
        await channel.BasicPublishAsync(connection.Options.Exchange, nameof(TransactionReceived), mandatory: true, props,
            JsonSerializer.SerializeToUtf8Bytes(message), cancellationToken);
    }
}

public sealed partial class RabbitMqConsumer(RabbitMqConnection connection, IServiceScopeFactory scopes, ILogger<RabbitMqConsumer> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var conn = await connection.GetAsync(stoppingToken);
                await using var channel = await conn.CreateChannelAsync(cancellationToken: stoppingToken);
                await channel.BasicQosAsync(0, connection.Options.Prefetch, false, stoppingToken);

                var consumer = new AsyncEventingBasicConsumer(channel);
                consumer.ReceivedAsync += async (_, ea) =>
                {
                    try
                    {
                        var message = JsonSerializer.Deserialize<TransactionReceived>(ea.Body.Span)!;
                        using var scope = scopes.CreateScope();
                        await scope.ServiceProvider.GetRequiredService<AssessTransactionHandler>().HandleAsync(message, stoppingToken);
                        await channel.BasicAckAsync(ea.DeliveryTag, false, stoppingToken);
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        LogFailure(logger, ex);
                        // First failure: retry once; second failure goes to the dead-letter queue.
                        await channel.BasicNackAsync(ea.DeliveryTag, false, requeue: !ea.Redelivered, stoppingToken);
                    }
                };

                await channel.BasicConsumeAsync(connection.Options.Queue, autoAck: false, consumer, stoppingToken);
                await Task.Delay(Timeout.Infinite, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
            catch (Exception ex)
            {
                LogFailure(logger, ex);
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken); // broker down: back off and reconnect
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "RabbitMQ consumer error")]
    private static partial void LogFailure(ILogger logger, Exception ex);
}
