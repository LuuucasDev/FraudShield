namespace FraudShield.Application.Abstractions;

public sealed record TransactionReceived(Guid TransactionId);

/// <summary>Publishes integration events. Implementations: in-memory (dev/tests) and RabbitMQ.</summary>
public interface IMessageBus
{
    Task PublishAsync(TransactionReceived message, CancellationToken cancellationToken);
}
