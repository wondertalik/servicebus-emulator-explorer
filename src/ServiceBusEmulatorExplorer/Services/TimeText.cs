using System.Globalization;

namespace ServiceBusEmulatorExplorer.Services;

/// <summary>
/// A point in time as the UI shows it, and the other form for the hover text.
/// </summary>
public sealed record TimeText(string Shown, string Hover)
{
    private const string Seconds = "yyyy-MM-dd HH:mm:ss";

    private const string Milliseconds = "yyyy-MM-dd HH:mm:ss.fff";

    /// <summary>
    /// Formats a time for the user's setting.
    /// </summary>
    public static TimeText Format(DateTimeOffset time, UiSettings settings, bool milliseconds = false)
    {
        return Format(time, settings.Time, settings.Zone, milliseconds);
    }

    /// <summary>
    /// Formats a time in the browser's zone or in UTC. While the zone is unknown, both forms are UTC.
    /// </summary>
    public static TimeText Format(DateTimeOffset time, TimeDisplay display, TimeZoneInfo? zone,
        bool milliseconds = false)
    {
        string shownFormat = milliseconds ? Milliseconds : Seconds;
        string utc = time.UtcDateTime.ToString(shownFormat, CultureInfo.InvariantCulture) + " UTC";
        string utcHover = time.UtcDateTime.ToString(Milliseconds, CultureInfo.InvariantCulture) + " UTC";
        if (zone is null)
        {
            return new TimeText(utc, utcHover);
        }

        DateTimeOffset local = TimeZoneInfo.ConvertTime(time, zone);
        return display == TimeDisplay.Utc
            ? new TimeText(utc, local.ToString(Milliseconds, CultureInfo.InvariantCulture) + " local")
            : new TimeText(local.ToString(shownFormat, CultureInfo.InvariantCulture), utcHover);
    }
}

/// <summary>
/// How times are shown: in the browser's time zone or in UTC.
/// </summary>
public enum TimeDisplay
{
    Local,

    Utc
}
