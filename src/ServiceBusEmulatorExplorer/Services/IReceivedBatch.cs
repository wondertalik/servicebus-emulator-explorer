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
    /// Receives again over the same receiver and returns the number of new messages. Messages still locked are
    /// kept; the others are cleared.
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
}
