namespace ServiceBusEmulatorExplorer.Mcp.Models;

/// <summary>
/// Result of <c>send_message</c>: the message ID, and for a scheduled message its sequence number and time.
/// </summary>
public sealed record SendResult(
    string Target,
    string MessageId,
    long? SequenceNumber,
    DateTimeOffset? ScheduledEnqueueTimeUtc);
