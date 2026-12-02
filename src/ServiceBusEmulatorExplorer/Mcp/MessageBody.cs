using System.Text;
using System.Text.Json;
using System.Text.Unicode;

namespace ServiceBusEmulatorExplorer.Mcp;

/// <summary>
/// A message body as a tool returns it: exactly one of <see cref="Json"/>, <see cref="Text"/> and
/// <see cref="Base64"/> is set.
/// </summary>
public sealed record MessageBodyForm(JsonElement? Json, string? Text, string? Base64, int Bytes, bool Truncated);

/// <summary>
/// Chooses the body form: JSON when the whole body is valid JSON nested at most <see cref="MaxJsonDepth"/> levels,
/// text when it is strict UTF-8, base64 otherwise.
/// A body longer than the limit is cut there (a truncated JSON body is returned as text) and never splits a UTF-8
/// sequence.
/// </summary>
public static class MessageBody
{
    /// <summary>
    /// Deepest JSON returned as JSON. The serializer for tool results stops at depth 64 and the result and the
    /// protocol envelope nest the body further, so a deeper body is returned as text.
    /// </summary>
    public const int MaxJsonDepth = 48;

    private static readonly JsonDocumentOptions JsonOptions = new() { MaxDepth = MaxJsonDepth };

    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false,
        throwOnInvalidBytes: true);

    public static MessageBodyForm Describe(ReadOnlyMemory<byte> body, int maxBytes)
    {
        ReadOnlySpan<byte> bytes = body.Span;
        bool isText = IsStrictUtf8(bytes);
        if (bytes.Length <= maxBytes)
        {
            if (isText && TryParseJson(body) is { } json)
            {
                return new MessageBodyForm(json, null, null, bytes.Length, false);
            }

            return isText
                ? new MessageBodyForm(null, StrictUtf8.GetString(bytes), null, bytes.Length, false)
                : new MessageBodyForm(null, null, Convert.ToBase64String(bytes), bytes.Length, false);
        }

        if (!isText)
        {
            return new MessageBodyForm(null, null, Convert.ToBase64String(bytes[..maxBytes]), bytes.Length, true);
        }

        int cut = maxBytes;
        // Back off to the start of a character: UTF-8 continuation bytes look like 10xxxxxx.
        while (cut > 0 && (bytes[cut] & 0xC0) == 0x80)
        {
            cut--;
        }

        return new MessageBodyForm(null, StrictUtf8.GetString(bytes[..cut]), null, bytes.Length, true);
    }

    private static bool IsStrictUtf8(ReadOnlySpan<byte> bytes)
    {
        return Utf8.IsValid(bytes);
    }

    private static JsonElement? TryParseJson(ReadOnlyMemory<byte> body)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(body, JsonOptions);
            // A JSON null would leave all three body fields null, so the literal is returned as text.
            return document.RootElement.ValueKind == JsonValueKind.Null ? null : document.RootElement.Clone();
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
