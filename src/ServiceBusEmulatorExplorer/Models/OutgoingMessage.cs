namespace ServiceBusEmulatorExplorer.Models;

/// <summary>
/// A message to send, as the send panel or <c>send_message</c> collects it.
/// </summary>
public sealed record OutgoingMessage
{
    public const string DefaultContentType = "application/json";

    public required string Body { get; init; }

    public string? ContentType { get; init; } = DefaultContentType;

    public string? Subject { get; init; }

    public string? MessageId { get; init; }

    public string? CorrelationId { get; init; }

    /// <summary>
    /// Where a receiver is asked to send its reply.
    /// </summary>
    public string? ReplyTo { get; init; }

    /// <summary>
    /// The session the reply belongs in, for a reply sent to a session-enabled entity.
    /// </summary>
    public string? ReplyToSessionId { get; init; }

    /// <summary>
    /// The address the message is meant for; Service Bus carries it and does not act on it.
    /// </summary>
    public string? To { get; init; }

    /// <summary>
    /// Required by a session-enabled queue.
    /// </summary>
    public string? SessionId { get; init; }

    /// <summary>
    /// Values are a string, long, double, bool or DateTimeOffset, sent with that type.
    /// </summary>
    public IReadOnlyDictionary<string, object> ApplicationProperties { get; init; } = new Dictionary<string, object>();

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
