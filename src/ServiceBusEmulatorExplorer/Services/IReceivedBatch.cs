using ServiceBusEmulatorExplorer.Models;

namespace ServiceBusEmulatorExplorer.Services;

/// <summary>
/// The messages one explorer page received and the locks it holds on them, over one open receiver. Disposing it
/// releases every message that is still locked and closes the receiver.
/// </summary>
public interface IReceivedBatch : IAsyncDisposable
{
    EntityAddress Entity { get; }

    SubQueueKind SubQueue { get; }

    /// <summary>
    /// The received messages with their current status; a lock that has run out shows as
    /// <see cref="ReceivedStatus.LockExpired"/>.
    /// </summary>
    IReadOnlyList<ReceivedMessage> Messages { get; }

    /// <summary>
    /// Receives again and returns the number of new messages: under a lock over the same receiver, or in
    /// receive-and-delete mode over one of its own. Messages still locked are kept; the others are cleared.
    /// </summary>
    Task<int> ReceiveMoreAsync(ReceiveOptions options, CancellationToken cancellationToken);

    /// <summary>
    /// Completes the held messages with these sequence numbers, which removes them from the entity.
    /// </summary>
    Task<IReadOnlyList<SettleOutcome>> CompleteAsync(IReadOnlyCollection<long> sequenceNumbers,
        CancellationToken cancellationToken);

    /// <summary>
    /// Releases the locks of the held messages with these sequence numbers; they are available again at once.
    /// </summary>
    Task<IReadOnlyList<SettleOutcome>> AbandonAsync(IReadOnlyCollection<long> sequenceNumbers,
        CancellationToken cancellationToken);

    /// <summary>
    /// Moves the held messages with these sequence numbers to the dead-letter queue with a reason and
    /// description. Refused when the messages were received from the dead-letter queue.
    /// </summary>
    Task<HeldDeadLetterResult> DeadLetterAsync(IReadOnlyCollection<long> sequenceNumbers, string reason,
        string? description, CancellationToken cancellationToken);
}
