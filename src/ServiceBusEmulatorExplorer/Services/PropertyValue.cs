using System.Globalization;
using System.Text.Json;
using ServiceBusEmulatorExplorer.Models;

namespace ServiceBusEmulatorExplorer.Services;

/// <summary>
/// Turns typed text or a JSON value into an application property value: a string, long, double, bool or
/// DateTimeOffset. A refusal names the property and the expected format, never the value.
/// </summary>
public static class PropertyValue
{
    private static readonly string[] IsoTimeFormats =
    [
        "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'",
        "yyyy-MM-dd'T'HH:mm'Z'",
        "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFzzz",
        "yyyy-MM-dd'T'HH:mmzzz"
    ];

    /// <summary>
    /// Parses text typed for a property of the given type.
    /// </summary>
    public static object Parse(string key, PropertyType type, string text)
    {
        return type switch
        {
            PropertyType.Number => ParseNumber(text.Trim()) ??
                                   throw new FormatException(
                                       $"The property \"{key}\" is not a number, for example 42 or 2.5."),
            PropertyType.Boolean => bool.TryParse(text.Trim(), out bool flag)
                ? flag
                : throw new FormatException($"The property \"{key}\" is not true or false."),
            PropertyType.Date => TryParseTime(text.Trim(), out DateTimeOffset time)
                ? time
                : throw new FormatException(
                    $"The property \"{key}\" is not a date with Z or an offset, for example 2026-12-13T10:00:00Z."),
            _ => text
        };
    }

    /// <summary>
    /// Takes a JSON string, number or boolean; a whole number in the long range becomes a long, any other a double.
    /// </summary>
    public static object FromJson(string key, JsonElement value)
    {
        return value.ValueKind switch
        {
            JsonValueKind.String => value.GetString()!,
            // Boxed apart: a plain conditional would widen the long to double.
            JsonValueKind.Number => value.TryGetInt64(out long whole) ? (object) whole : value.GetDouble(),
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => throw new FormatException($"The property \"{key}\" must be a string, number or boolean.")
        };
    }

    /// <summary>
    /// The invariant text of a value, as counted towards the size limit and shown to the user.
    /// </summary>
    public static string Text(object value)
    {
        return value switch
        {
            string text => text,
            bool flag => flag ? "true" : "false",
            double number => number.ToString("R", CultureInfo.InvariantCulture),
            DateTimeOffset time => time.ToString("O", CultureInfo.InvariantCulture),
            _ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? ""
        };
    }

    /// <summary>
    /// An ISO 8601 time that names its offset: Z or +hh:mm.
    /// </summary>
    public static bool TryParseTime(string text, out DateTimeOffset time)
    {
        // The offset must be written +hh:mm: the zzz specifier alone also takes +hhmm.
        bool hasOffset = text.EndsWith('Z') || (text.Length > 6 && text[^3] == ':' && text[^6] is '+' or '-');
        time = default;
        return hasOffset && DateTimeOffset.TryParseExact(text, IsoTimeFormats, CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out time);
    }

    private static object? ParseNumber(string text)
    {
        if (long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long whole))
        {
            return whole;
        }

        return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) &&
               double.IsFinite(number)
            ? number
            : null;
    }
}
