namespace ServiceBusEmulatorExplorer.Models;

/// <summary>
/// Everything the detail panel shows for one peeked message.
/// </summary>
public sealed record MessageDetail
{
    public required long SequenceNumber { get; init; }

    public required string MessageId { get; init; }

    public required string State { get; init; }

    public required int DeliveryCount { get; init; }

    public required DateTimeOffset EnqueuedTime { get; init; }

    public required DateTimeOffset ScheduledEnqueueTime { get; init; }

    public required DateTimeOffset ExpiresAt { get; init; }

    public required TimeSpan TimeToLive { get; init; }

    public required string? ContentType { get; init; }

    public required string? CorrelationId { get; init; }

    public required string? SessionId { get; init; }

    public required string? PartitionKey { get; init; }

    public required string? ReplyTo { get; init; }

    public required string? To { get; init; }

    public required string? Subject { get; init; }

    public required BinaryData Body { get; init; }

    /// <summary>
    /// Application properties with their values as text.
    /// </summary>
    public required IReadOnlyDictionary<string, string> ApplicationProperties { get; init; }

    public required string? DeadLetterReason { get; init; }

    public required string? DeadLetterErrorDescription { get; init; }

    public required string? DeadLetterSource { get; init; }
}
