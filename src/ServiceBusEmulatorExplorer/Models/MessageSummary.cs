namespace ServiceBusEmulatorExplorer.Models;

/// <summary>
/// One peeked message as the grid shows it.
/// </summary>
public sealed record MessageSummary(
    long SequenceNumber,
    string MessageId,
    DateTimeOffset EnqueuedTime,
    int DeliveryCount,
    string State,
    long BodySize,
    string? Subject);

/// <summary>
/// Which part of an entity to peek: its messages or its dead-letter sub-queue.
/// </summary>
public enum SubQueueKind
{
    Main,

    DeadLetter
}
