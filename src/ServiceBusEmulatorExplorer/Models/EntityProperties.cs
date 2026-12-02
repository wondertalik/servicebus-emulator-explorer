namespace ServiceBusEmulatorExplorer.Models;

public enum EntityKind
{
    Queue,

    Topic,

    Subscription
}

/// <summary>
/// An entity's settings as the emulator's admin API reports them; a field is null when the kind does not have it.
/// </summary>
public sealed record EntityProperties
{
    public required EntityKind Kind { get; init; }

    public required string Status { get; init; }

    public required TimeSpan DefaultMessageTimeToLive { get; init; }

    /// <summary>
    /// Queue and subscription.
    /// </summary>
    public TimeSpan? LockDuration { get; init; }

    public int? MaxDeliveryCount { get; init; }

    public bool? DeadLetteringOnMessageExpiration { get; init; }

    public bool? RequiresSession { get; init; }

    public string? ForwardTo { get; init; }

    public string? ForwardDeadLetteredMessagesTo { get; init; }

    /// <summary>
    /// Queue and topic.
    /// </summary>
    public long? MaxSizeInMegabytes { get; init; }

    public bool? RequiresDuplicateDetection { get; init; }

    public TimeSpan? DuplicateDetectionHistoryTimeWindow { get; init; }
}
