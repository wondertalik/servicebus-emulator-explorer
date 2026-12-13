using System.Globalization;

namespace ServiceBusEmulatorExplorer.Services;

/// <summary>
/// The width of a resizable side panel, in rem: at least 26rem, at most 90% of the window.
/// </summary>
public static class PanelWidth
{
    public const double Default = 44;

    public const double Min = 26;

    /// <summary>
    /// How far one arrow key moves the panel's edge.
    /// </summary>
    public const double Step = 2;

    private const double MaxShareOfWindow = 0.9;

    /// <summary>
    /// The width kept inside the limits; without a known window width only the minimum applies.
    /// </summary>
    public static double Clamp(double width, double? windowWidth)
    {
        double clamped = windowWidth is { } window ? Math.Min(width, Max(window)) : width;
        return Math.Max(Min, clamped);
    }

    /// <summary>
    /// The largest width for a window; never below the minimum, so a narrow window still gets a usable value.
    /// </summary>
    public static double Max(double windowWidth)
    {
        return Math.Max(Min, Math.Round(windowWidth * MaxShareOfWindow, 2));
    }

    /// <summary>
    /// A stored width, clamped; the default when nothing usable is stored.
    /// </summary>
    public static double FromStored(string? stored, double? windowWidth)
    {
        return double.TryParse(stored, NumberStyles.Float, CultureInfo.InvariantCulture, out double width) &&
               double.IsFinite(width)
            ? Clamp(width, windowWidth)
            : Clamp(Default, windowWidth);
    }

    public static string ToStored(double width)
    {
        return width.ToString("0.##", CultureInfo.InvariantCulture);
    }
}
