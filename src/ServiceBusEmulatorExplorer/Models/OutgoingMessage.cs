namespace ServiceBusEmulatorExplorer.Models;

/// <summary>
/// A message to send, as the send dialog collects it.
/// </summary>
/// <summary>
/// A message that was sent: its ID, and the sequence number when it was scheduled.
/// </summary>
public sealed record SentMessage(string MessageId, long? SequenceNumber);

public sealed record OutgoingMessage
{
    public const string DefaultContentType = "application/json";

    public required string Body { get; init; }

    public string? ContentType { get; init; } = DefaultContentType;

    public string? Subject { get; init; }

    public string? MessageId { get; init; }

    public string? CorrelationId { get; init; }

    /// <summary>
    /// Required by a session-enabled queue.
    /// </summary>
    public string? SessionId { get; init; }

    public IReadOnlyDictionary<string, string> ApplicationProperties { get; init; } = new Dictionary<string, string>();

    /// <summary>
    /// Sends as a scheduled message when set.
    /// </summary>
    public DateTimeOffset? ScheduledEnqueueTime { get; init; }

    /// <summary>
    /// The message's own time to live; the entity default applies when null.
    /// </summary>
    public TimeSpan? TimeToLive { get; init; }
}

/// <summary>
/// Where a message is sent: a queue, or a topic (every subscription whose rules match receives it).
/// </summary>
public sealed record SendTarget(string Name, bool IsTopic)
{
    public static SendTarget Queue(string name)
    {
        return new SendTarget(name, false);
    }

    public static SendTarget Topic(string name)
    {
        return new SendTarget(name, true);
    }

    public override string ToString()
    {
        return IsTopic ? $"topic {Name}" : $"queue {Name}";
    }
}
