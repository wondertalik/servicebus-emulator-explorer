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
            foreach (SystemProperty property in MessageSystemProperties.Of(detail, entityDefaultTimeToLive))
            {
                WriteValue(writer, property);
            }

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

    private static void WriteValue(Utf8JsonWriter writer, SystemProperty property)
    {
        switch (property.Value)
        {
            case null:
                writer.WriteNull(property.Name);
                break;
            case string text:
                writer.WriteString(property.Name, text);
                break;
            case long number:
                writer.WriteNumber(property.Name, number);
                break;
            case DateTimeOffset time:
                writer.WriteString(property.Name, Time(time));
                break;
            case TimeSpan span:
                writer.WriteString(property.Name, MessageSystemProperties.FormatSpan(span));
                break;
            default:
                // A new kind of value must get its own form here; writing null for it would hide the property.
                // The tests format every system property, so this fails there and not on the page.
                throw new InvalidOperationException(
                    $"No JSON form for the type of the system property {property.Name}");
        }
    }

    private static string Time(DateTimeOffset time)
    {
        return time.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
    }
}
