using System.Globalization;
using ServiceBusEmulatorExplorer.Models;

namespace ServiceBusEmulatorExplorer.Services;

/// <summary>
/// One system property of a message: its name as shown, its value (text, a whole number, a time, a time span or
/// nothing), and a note in words where the value alone does not tell the whole story.
/// </summary>
public sealed record SystemProperty(string Name, object? Value, string? Note = null);

/// <summary>
/// The system properties of a message in the order they are shown. The Message Properties tab and the JSON copy
/// both read this list, so they always have the same names and the same expiry rule.
/// </summary>
public static class MessageSystemProperties
{
    public static IReadOnlyList<SystemProperty> Of(MessageDetail detail, TimeSpan? entityDefaultTimeToLive)
    {
        (SystemProperty expires, SystemProperty timeToLive) = Expiry(detail, entityDefaultTimeToLive);
        return
        [
            new SystemProperty("Message ID", detail.MessageId),
            new SystemProperty("Sequence number", detail.SequenceNumber),
            new SystemProperty("State", detail.State),
            new SystemProperty("Delivery count", (long) detail.DeliveryCount),
            new SystemProperty("Enqueued", detail.EnqueuedTime),
            new SystemProperty("Scheduled enqueue",
                detail.ScheduledEnqueueTime == default ? null : detail.ScheduledEnqueueTime),
            expires,
            timeToLive,
            new SystemProperty("Content type", detail.ContentType),
            new SystemProperty("Correlation ID", detail.CorrelationId),
            new SystemProperty("Session ID", detail.SessionId),
            new SystemProperty("Partition key", detail.PartitionKey),
            new SystemProperty("Subject", detail.Subject),
            new SystemProperty("Reply to", detail.ReplyTo),
            new SystemProperty("To", detail.To)
        ];
    }

    public static string FormatSpan(TimeSpan span)
    {
        return span.ToString("c", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// A message without its own time to live expires by the entity's default; the notes say so instead of "never".
    /// </summary>
    private static (SystemProperty Expires, SystemProperty TimeToLive) Expiry(MessageDetail detail,
        TimeSpan? entityDefault)
    {
        const string expires = "Expires";
        const string timeToLive = "Time to live";
        if (detail.TimeToLive != TimeSpan.MaxValue)
        {
            return (new SystemProperty(expires, detail.ExpiresAt), new SystemProperty(timeToLive, detail.TimeToLive));
        }

        if (entityDefault is not { } defaultTimeToLive)
        {
            return (new SystemProperty(expires, null, "By the entity's default time to live"),
                new SystemProperty(timeToLive, null, "Not set on the message; the entity's default applies"));
        }

        if (defaultTimeToLive == TimeSpan.MaxValue ||
            DateTimeOffset.MaxValue - detail.EnqueuedTime <= defaultTimeToLive)
        {
            return (new SystemProperty(expires, null, "Never: neither the message nor the entity has a time to live"),
                new SystemProperty(timeToLive, null, "Not set on the message or the entity"));
        }

        return (new SystemProperty(expires, detail.EnqueuedTime + defaultTimeToLive, "(entity default)"),
            new SystemProperty(timeToLive, null,
                $"Not set on the message; the entity default {FormatSpan(defaultTimeToLive)} applies"));
    }
}
