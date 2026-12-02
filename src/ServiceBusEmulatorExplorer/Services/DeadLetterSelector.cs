using System.Text.Json;
using Azure.Messaging.ServiceBus;

namespace ServiceBusEmulatorExplorer.Services;

/// <summary>
/// Which dead letters a re-send picks: by message ID, by sequence number, or by a field of a JSON body compared as a
/// string. Selector values are matched only; they are never logged or put into a message.
/// </summary>
public sealed class DeadLetterSelector
{
    private readonly Func<ServiceBusReceivedMessage, bool> _matches;

    private DeadLetterSelector(string kind, Func<ServiceBusReceivedMessage, bool> matches)
    {
        Kind = kind;
        _matches = matches;
    }

    /// <summary>
    /// What kind of selector this is, for logs: never its value.
    /// </summary>
    public string Kind { get; }

    public static DeadLetterSelector ByMessageId(string messageId)
    {
        return new DeadLetterSelector("message ID", message => message.MessageId == messageId);
    }

    public static DeadLetterSelector BySequenceNumber(long sequenceNumber)
    {
        return new DeadLetterSelector("sequence number", message => message.SequenceNumber == sequenceNumber);
    }

    /// <param name="path">Dot-separated property names; a number selects an array element.</param>
    /// <param name="value">Compared with the field's text: a string as it is, a number or boolean as JSON.</param>
    public static DeadLetterSelector ByBodyField(string path, string value)
    {
        string[] segments = path.Split('.');
        return new DeadLetterSelector("body field", message => BodyFieldEquals(message.Body, segments, value));
    }

    public bool Matches(ServiceBusReceivedMessage message)
    {
        return _matches(message);
    }

    /// <summary>
    /// True when the body is JSON and the field at the path holds the value. A body that is not JSON, a missing
    /// field, an object and an array never match.
    /// </summary>
    public static bool BodyFieldEquals(BinaryData body, IReadOnlyList<string> segments, string value)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(body.ToMemory());
            JsonElement current = document.RootElement;
            foreach (string segment in segments)
            {
                if (current.ValueKind == JsonValueKind.Object && current.TryGetProperty(segment, out JsonElement child))
                {
                    current = child;
                }
                else if (current.ValueKind == JsonValueKind.Array && int.TryParse(segment, out int index)
                                                                  && index >= 0
                                                                  && index < current.GetArrayLength())
                {
                    current = current[index];
                }
                else
                {
                    return false;
                }
            }

            return current.ValueKind switch
            {
                JsonValueKind.String => current.GetString() == value,
                JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False or JsonValueKind.Null =>
                    current.GetRawText() == value,
                _ => false
            };
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
