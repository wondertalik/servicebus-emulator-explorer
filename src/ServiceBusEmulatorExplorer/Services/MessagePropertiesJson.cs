using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using ServiceBusEmulatorExplorer.Models;

namespace ServiceBusEmulatorExplorer.Services;

/// <summary>
/// The properties of one message as an indented JSON document, for the clipboard: the objects <c>deadLetter</c>
/// (only for a dead-lettered message), <c>system</c> and <c>application</c>, with the names the panel shows.
/// </summary>
public static class MessagePropertiesJson
{
    // Text is kept as it is (no \u escapes for non-ASCII or markup characters): the document goes to the clipboard.
    private static readonly JsonWriterOptions Options = new()
    {
        Indented = true, NewLine = "\n", Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    /// <summary>
    /// Times are ISO 8601 in UTC whatever the display setting; a property without a value is <c>null</c>.
    /// </summary>
    public static string Format(MessageDetail detail, TimeSpan? entityDefaultTimeToLive)
    {
        using MemoryStream stream = new();
        using (Utf8JsonWriter writer = new(stream, Options))
        {
            writer.WriteStartObject();
            if (detail.DeadLetterReason is not null || detail.DeadLetterErrorDescription is not null)
            {
                writer.WriteStartObject("deadLetter");
                writer.WriteString("Reason", detail.DeadLetterReason);
                writer.WriteString("Description", detail.DeadLetterErrorDescription);
                writer.WriteString("Source", detail.DeadLetterSource);
                writer.WriteEndObject();
            }

            writer.WriteStartObject("system");
            writer.WriteString("Message ID", detail.MessageId);
            writer.WriteNumber("Sequence number", detail.SequenceNumber);
            writer.WriteString("State", detail.State);
            writer.WriteNumber("Delivery count", detail.DeliveryCount);
            writer.WriteString("Enqueued", Time(detail.EnqueuedTime));
            writer.WriteString("Scheduled enqueue",
                detail.ScheduledEnqueueTime == default ? null : Time(detail.ScheduledEnqueueTime));
            writer.WriteString("Expires",
                Expiry(detail, entityDefaultTimeToLive) is { } expires ? Time(expires) : null);
            writer.WriteString("Time to live",
                detail.TimeToLive == TimeSpan.MaxValue
                    ? null
                    : detail.TimeToLive.ToString("c", CultureInfo.InvariantCulture));
            writer.WriteString("Content type", detail.ContentType);
            writer.WriteString("Correlation ID", detail.CorrelationId);
            writer.WriteString("Session ID", detail.SessionId);
            writer.WriteString("Partition key", detail.PartitionKey);
            writer.WriteString("Subject", detail.Subject);
            writer.WriteString("Reply to", detail.ReplyTo);
            writer.WriteString("To", detail.To);
            writer.WriteEndObject();

            writer.WriteStartObject("application");
            foreach ((string name, string value) in detail.ApplicationProperties.OrderBy(property => property.Key,
                         StringComparer.Ordinal))
            {
                writer.WriteString(name, value);
            }

            writer.WriteEndObject();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.GetBuffer(), 0, (int) stream.Length);
    }

    /// <summary>
    /// When the message expires: by its own time to live, else by the entity's default; null when it never does or
    /// the default is not known.
    /// </summary>
    private static DateTimeOffset? Expiry(MessageDetail detail, TimeSpan? entityDefault)
    {
        if (detail.TimeToLive != TimeSpan.MaxValue)
        {
            return detail.ExpiresAt;
        }

        return entityDefault is { } timeToLive && timeToLive != TimeSpan.MaxValue &&
               DateTimeOffset.MaxValue - detail.EnqueuedTime > timeToLive
            ? detail.EnqueuedTime + timeToLive
            : null;
    }

    private static string Time(DateTimeOffset time)
    {
        return time.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
    }
}
