using System.Globalization;

namespace ServiceBusEmulatorExplorer.Services;

/// <summary>
/// Display settings of one browser tab, kept in the browser's local storage under the <c>explorer.</c> prefix.
/// Unknown, damaged or unreadable values fall back to the defaults.
/// </summary>
public sealed class UiSettings(BrowserScript script)
{
    public const int DefaultPageSizeDefault = 25;

    /// <summary>
    /// The page sizes the explorer offers.
    /// </summary>
    public static readonly IReadOnlyList<int> PageSizes = [10, 25, 50, 100];

    private Task? _loading;

    public ThemeChoice Theme { get; private set; } = ThemeChoice.System;

    public TimeDisplay Time { get; private set; } = TimeDisplay.Local;

    /// <summary>
    /// The page size a newly opened explorer starts with.
    /// </summary>
    public int DefaultPageSize { get; private set; } = DefaultPageSizeDefault;

    /// <summary>
    /// The browser's time zone; null until it is read or when the browser could not tell it.
    /// </summary>
    public TimeZoneInfo? Zone { get; private set; }

    /// <summary>
    /// How the local zone is named in the settings: its IANA name, or its UTC offset when the server cannot
    /// resolve the name and uses the browser's current offset instead.
    /// </summary>
    public string? ZoneLabel { get; private set; }

    public event Action? Changed;

    /// <summary>
    /// Reads the stored settings once; later calls wait for that first read. Needs a rendered page (script access).
    /// </summary>
    public Task LoadAsync()
    {
        return _loading ??= ReadAllAsync();
    }

    public async Task SetThemeAsync(ThemeChoice theme)
    {
        Theme = theme;
        Changed?.Invoke();
        await script.WriteAsync("theme", ThemeText(theme));
    }

    public async Task SetTimeAsync(TimeDisplay time)
    {
        Time = time;
        Changed?.Invoke();
        await script.WriteAsync("time", time == TimeDisplay.Utc ? "utc" : "local");
    }

    public async Task SetDefaultPageSizeAsync(int pageSize)
    {
        DefaultPageSize = PageSizes.Contains(pageSize) ? pageSize : DefaultPageSizeDefault;
        Changed?.Invoke();
        await script.WriteAsync("page-size", DefaultPageSize.ToString(CultureInfo.InvariantCulture));
    }

    private async Task ReadAllAsync()
    {
        Theme = ParseTheme(await script.ReadAsync("theme"));
        Time = await script.ReadAsync("time") == "utc" ? TimeDisplay.Utc : TimeDisplay.Local;
        DefaultPageSize = int.TryParse(await script.ReadAsync("page-size"), NumberStyles.None,
            CultureInfo.InvariantCulture,
            out int pageSize) && PageSizes.Contains(pageSize)
            ? pageSize
            : DefaultPageSizeDefault;
        (Zone, ZoneLabel) = ResolveZone(await script.TimeZoneAsync());
        Changed?.Invoke();
    }

    /// <summary>
    /// The zone by its name when the server knows it; otherwise a fixed zone with the browser's current offset,
    /// which is right for every time on the same side of a daylight-saving change.
    /// </summary>
    public static (TimeZoneInfo? Zone, string? Label) ResolveZone(BrowserTimeZone? browser)
    {
        if (browser is null)
        {
            return (null, null);
        }

        if (!string.IsNullOrEmpty(browser.Name) &&
            TimeZoneInfo.TryFindSystemTimeZoneById(browser.Name, out TimeZoneInfo? zone))
        {
            return (zone, browser.Name);
        }

        TimeSpan offset = TimeSpan.FromMinutes(Math.Clamp(browser.OffsetMinutes, -14 * 60, 14 * 60));
        string label = $"UTC{(offset < TimeSpan.Zero ? "-" : "+")}{offset.Duration():hh\\:mm}";
        return (TimeZoneInfo.CreateCustomTimeZone(label, offset, label, label), label);
    }

    private static ThemeChoice ParseTheme(string? value)
    {
        return value switch
        {
            "light" => ThemeChoice.Light,
            "dark" => ThemeChoice.Dark,
            _ => ThemeChoice.System
        };
    }

    private static string ThemeText(ThemeChoice theme)
    {
        return theme switch
        {
            ThemeChoice.Light => "light",
            ThemeChoice.Dark => "dark",
            _ => "system"
        };
    }
}

/// <summary>
/// What the script module reports about the browser's time zone.
/// </summary>
public sealed record BrowserTimeZone(string? Name, int OffsetMinutes);

/// <summary>
/// The theme the user chose; System follows the operating system.
/// </summary>
public enum ThemeChoice
{
    System,

    Light,

    Dark
}
