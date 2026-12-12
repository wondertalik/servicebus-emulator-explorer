namespace ServiceBusEmulatorExplorer.Models;

public enum ReceiveKind
{
    /// <summary>
    /// The messages are locked and stay on the entity until they are settled.
    /// </summary>
    PeekLock,

    /// <summary>
    /// The messages are removed from the entity as they are received.
    /// </summary>
    ReceiveAndDelete
}

/// <summary>
/// How a receive takes messages, how many it asks for and how long it waits for the first one.
/// </summary>
public sealed record ReceiveOptions
{
    public required ReceiveKind Mode { get; init; }

    public required int MaxMessages { get; init; }

    public required TimeSpan MaxWait { get; init; }
}

public enum ReceivedStatus
{
    /// <summary>
    /// Received under a lock that this explorer page holds.
    /// </summary>
    Locked,

    Completed,

    /// <summary>
    /// The lock was released; the message is available again.
    /// </summary>
    Abandoned,

    DeadLettered,

    /// <summary>
    /// The lock ran out before the message was settled; the message is available again.
    /// </summary>
    LockExpired,

    /// <summary>
    /// Received in receive-and-delete mode: no longer on the entity.
    /// </summary>
    Removed,

    /// <summary>
    /// An action on the message failed or timed out; what happened to it is in the error text.
    /// </summary>
    Failed
}

/// <summary>
/// One received message as the page shows it. <see cref="LockedUntil"/> is null when it was not received under
/// a lock.
/// </summary>
public sealed record ReceivedMessage(
    MessageDetail Detail,
    ReceivedStatus Status,
    DateTimeOffset? LockedUntil,
    string? Error = null)
{
    public long SequenceNumber => Detail.SequenceNumber;
}

/// <summary>
/// What an action did to one held message.
/// </summary>
public sealed record SettleOutcome(long SequenceNumber, ReceivedStatus Status, string? Error = null);

/// <summary>
/// Outcome of dead-lettering held messages. <see cref="ForwardedTo"/> is set when the entity forwards its
/// dead-lettered messages, which then are not in its own dead-letter queue.
/// </summary>
public sealed record HeldDeadLetterResult(IReadOnlyList<SettleOutcome> Outcomes, string? ForwardedTo);
