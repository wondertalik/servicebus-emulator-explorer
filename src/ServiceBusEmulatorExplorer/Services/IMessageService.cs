using ServiceBusEmulatorExplorer.Models;

namespace ServiceBusEmulatorExplorer.Services;

/// <summary>
/// Reads messages over the explorer's single AMQP connection. Peek only: nothing changes on the broker.
/// </summary>
public interface IMessageService
{
    /// <summary>
    /// Counts messages by peeking, up to <see cref="MessageCounts.Limit" /> per sub-queue.
    /// </summary>
    Task<MessageCounts> CountAsync(EntityAddress entity, CancellationToken cancellationToken);

    /// <summary>
    /// Peeks up to <paramref name="count" /> messages, from the start or from a sequence number.
    /// </summary>
    Task<IReadOnlyList<MessageSummary>> PeekAsync(
        EntityAddress entity,
        SubQueueKind subQueue,
        long? fromSequenceNumber,
        int count,
        CancellationToken cancellationToken);

    /// <summary>
    /// Peeks the message with this sequence number; null when it is no longer there.
    /// </summary>
    Task<MessageDetail?> GetDetailAsync(
        EntityAddress entity,
        SubQueueKind subQueue,
        long sequenceNumber,
        CancellationToken cancellationToken);
}
