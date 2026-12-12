using ServiceBusEmulatorExplorer.Models;

namespace ServiceBusEmulatorExplorer.Services;

/// <summary>
/// Reads and writes messages over the explorer's single AMQP connection. Reads are peeks and change nothing;
/// every write passes the <see cref="WriteGuard" /> first.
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
    /// Peeks like <see cref="PeekAsync" />, with every property and the body of each message.
    /// </summary>
    Task<IReadOnlyList<MessageDetail>> PeekDetailsAsync(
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

    /// <summary>
    /// Sends one message to a queue or topic, or schedules it when it has a scheduled time.
    /// </summary>
    Task<SentMessage> SendAsync(SendTarget target, OutgoingMessage message, CancellationToken cancellationToken);

    /// <summary>
    /// Receives and completes messages in batches until the sub-queue is empty; on cancellation it stops and
    /// reports what was removed so far.
    /// </summary>
    Task<PurgeResult> PurgeAsync(EntityAddress entity, SubQueueKind subQueue, CancellationToken cancellationToken);

    /// <summary>
    /// Sends a copy of each selected dead-lettered message back to the entity (the topic, for a subscription) and
    /// completes the dead-lettered message only after its copy was sent. Messages read but not selected are
    /// abandoned, which raises their delivery count by one.
    /// </summary>
    Task<ResendResult> ResendDeadLettersAsync(
        EntityAddress entity,
        IReadOnlyCollection<long> sequenceNumbers,
        CancellationToken cancellationToken);

    /// <summary>
    /// Re-sends the dead letters a selector matches, found by peeking. Nothing is re-sent when none match, or when
    /// several match and <paramref name="allMatches"/> is false; the result then lists the matches.
    /// </summary>
    Task<ResendSelection> ResendDeadLettersAsync(
        EntityAddress entity,
        MessageSelector selector,
        bool allMatches,
        MessageIdMode mode,
        CancellationToken cancellationToken);

    /// <summary>
    /// Moves the selected messages to the dead-letter queue with a reason and description. They must be the first
    /// receivable messages of the queue or subscription; otherwise the call is refused before anything is
    /// received. As many messages are received as were selected, never more.
    /// </summary>
    Task<DeadLetterResult> DeadLetterAsync(
        EntityAddress entity,
        IReadOnlyCollection<long> sequenceNumbers,
        string reason,
        string? description,
        CancellationToken cancellationToken);

    /// <summary>
    /// Dead-letters the active messages a selector matches, found by peeking, under the same front-of-queue rule.
    /// Nothing is changed when none match, or when several match and <paramref name="allMatches"/> is false; the
    /// result then lists the matches.
    /// </summary>
    Task<DeadLetterSelection> DeadLetterAsync(
        EntityAddress entity,
        MessageSelector selector,
        bool allMatches,
        string reason,
        string? description,
        CancellationToken cancellationToken);

    /// <summary>
    /// Receives the next messages, under a lock or by removing them, and returns the handle that holds them. The
    /// caller disposes it, which releases what is still locked. An empty receive is an empty handle, not an error.
    /// </summary>
    Task<IReceivedBatch> ReceiveAsync(
        EntityAddress entity,
        SubQueueKind subQueue,
        ReceiveOptions options,
        CancellationToken cancellationToken);
}
