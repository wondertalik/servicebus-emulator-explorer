using Microsoft.JSInterop;

namespace ServiceBusEmulatorExplorer.Services;

/// <summary>
/// Display settings of one browser tab, kept in the browser's local storage under the <c>explorer.</c> prefix.
/// Unknown, damaged or unreadable values fall back to the defaults.
/// </summary>
public sealed class UiSettings(IJSRuntime js, ILogger<UiSettings> logger) : IAsyncDisposable
{
    public const string ModulePath = "./explorer.js";

    private Task? _loading;

    private IJSObjectReference? _module;

    public ThemeChoice Theme { get; private set; } = ThemeChoice.System;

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
        await WriteAsync("theme", ThemeText(theme));
    }

    public async ValueTask DisposeAsync()
    {
        if (_module is not null)
        {
            try
            {
                await _module.DisposeAsync();
            }
            catch (JSDisconnectedException)
            {
            }
        }
    }

    private async Task ReadAllAsync()
    {
        Theme = ParseTheme(await ReadAsync("theme"));
        Changed?.Invoke();
    }

    private async Task<string?> ReadAsync(string name)
    {
        try
        {
            _module ??= await js.InvokeAsync<IJSObjectReference>("import", ModulePath);
            return await _module.InvokeAsync<string?>("read", name);
        }
        catch (Exception exception) when (exception is JSException or JSDisconnectedException
                                              or InvalidOperationException or TaskCanceledException)
        {
            logger.LogDebug(exception, "Reading setting {Name} failed", name);
            return null;
        }
    }

    private async Task WriteAsync(string name, string value)
    {
        try
        {
            _module ??= await js.InvokeAsync<IJSObjectReference>("import", ModulePath);
            await _module.InvokeAsync<bool>("write", name, value);
        }
        catch (Exception exception) when (exception is JSException or JSDisconnectedException
                                              or InvalidOperationException or TaskCanceledException)
        {
            logger.LogDebug(exception, "Writing setting {Name} failed", name);
        }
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
/// The theme the user chose; System follows the operating system.
/// </summary>
public enum ThemeChoice
{
    System,

    Light,

    Dark
}
