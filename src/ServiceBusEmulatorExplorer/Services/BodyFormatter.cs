using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace ServiceBusEmulatorExplorer.Services;

public enum BodyKind
{
    Empty,

    Json,

    Text,

    Binary
}

/// <summary>
/// A message body ready to show as plain text; never markup.
/// </summary>
public sealed record FormattedBody(BodyKind Kind, string Text, bool Truncated);

/// <summary>
/// Turns a body into display text: pretty JSON, raw text, or a hex preview when it is not valid UTF-8.
/// </summary>
public static class BodyFormatter
{
    /// <summary>
    /// Characters shown before "show all" is needed.
    /// </summary>
    public const int DisplayLimit = 64 * 1024;

    private const int HexBytesPerLine = 16;

    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    // The text is shown as an escaped text node, so relaxed escaping keeps non-ASCII readable.
    private static readonly JsonWriterOptions PrettyJson = new()
    {
        Indented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        NewLine = "\n"
    };

    public static FormattedBody Format(ReadOnlyMemory<byte> body, bool showAll)
    {
        if (body.IsEmpty)
        {
            return new FormattedBody(BodyKind.Empty, "", false);
        }

        string text;
        try
        {
            text = StrictUtf8.GetString(body.Span);
        }
        catch (DecoderFallbackException)
        {
            return Hex(body.Span, showAll);
        }

        if (TryPrettyJson(body, out string? json))
        {
            return Limit(BodyKind.Json, json, showAll);
        }

        return Limit(BodyKind.Text, text, showAll);
    }

    private static bool TryPrettyJson(ReadOnlyMemory<byte> body, out string json)
    {
        json = "";
        ReadOnlySpan<byte> trimmed = body.Span.TrimStart(" \t\r\n"u8);
        if (trimmed.IsEmpty || (trimmed[0] != (byte) '{' && trimmed[0] != (byte) '['))
        {
            return false;
        }

        try
        {
            using JsonDocument document = JsonDocument.Parse(body);
            using MemoryStream output = new();
            using (Utf8JsonWriter writer = new(output, PrettyJson))
            {
                document.WriteTo(writer);
            }

            json = Encoding.UTF8.GetString(output.ToArray());
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static FormattedBody Hex(ReadOnlySpan<byte> bytes, bool showAll)
    {
        // A full line is "00000000  ", 16 bytes as "XX" with spaces between, and a newline: 58 characters.
        const int lineLength = 10 + (HexBytesPerLine * 3);
        int byteLimit = showAll ? bytes.Length : DisplayLimit / lineLength * HexBytesPerLine;
        bool truncated = bytes.Length > byteLimit;
        ReadOnlySpan<byte> shown = truncated ? bytes[..byteLimit] : bytes;

        StringBuilder builder = new((shown.Length / HexBytesPerLine * lineLength) + lineLength);
        for (int offset = 0; offset < shown.Length; offset += HexBytesPerLine)
        {
            if (offset > 0)
            {
                builder.Append('\n');
            }

            builder.Append(offset.ToString("X8")).Append("  ");
            ReadOnlySpan<byte> line = shown.Slice(offset, Math.Min(HexBytesPerLine, shown.Length - offset));
            for (int i = 0; i < line.Length; i++)
            {
                if (i > 0)
                {
                    builder.Append(' ');
                }

                builder.Append(line[i].ToString("X2"));
            }
        }

        return new FormattedBody(BodyKind.Binary, builder.ToString(), truncated);
    }

    private static FormattedBody Limit(BodyKind kind, string text, bool showAll)
    {
        if (showAll || text.Length <= DisplayLimit)
        {
            return new FormattedBody(kind, text, false);
        }

        int length = char.IsHighSurrogate(text[DisplayLimit - 1]) ? DisplayLimit - 1 : DisplayLimit;
        return new FormattedBody(kind, text[..length], true);
    }
}
