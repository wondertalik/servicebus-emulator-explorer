using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace ServiceBusEmulatorExplorer.Services;

/// <summary>
/// The only owner of the explorer's script module: local storage, the browser's time zone, the clipboard and panel
/// resizing.
/// Every call fails soft and returns its fallback when the browser cannot run it.
/// </summary>
public sealed class BrowserScript(IJSRuntime js, ILogger<BrowserScript> logger) : IAsyncDisposable
{
    public const string ModulePath = "./explorer.js";

    private IJSObjectReference? _module;

    /// <summary>
    /// A stored setting under the explorer's prefix; null when absent or unreadable.
    /// </summary>
    public Task<string?> ReadAsync(string name)
    {
        return CallAsync<string?>("read", null, name);
    }

    public Task<bool> WriteAsync(string name, string value)
    {
        return CallAsync("write", false, name, value);
    }

    /// <summary>
    /// The browser's zone name and current offset; null when the browser could not tell it.
    /// </summary>
    public Task<BrowserTimeZone?> TimeZoneAsync()
    {
        return CallAsync<BrowserTimeZone?>("timeZone", null);
    }

    /// <summary>
    /// Puts text on the clipboard; false when the browser refuses (it needs localhost or HTTPS).
    /// </summary>
    public Task<bool> CopyTextAsync(string text)
    {
        return CallAsync("copyText", false, text);
    }

    /// <summary>
    /// Closes any open dropdown list when the window is resized, so that it never floats away from its field. False
    /// when the browser could not set it up.
    /// </summary>
    public Task<bool> CloseDropdownsOnResizeAsync()
    {
        return CallAsync("closeDropdownsOnResize", false);
    }

    /// <summary>
    /// Listens for the keys that must not also scroll the page: Space on a focused message row opens it, and the
    /// arrow keys, Home and End choose a tab of the message panel. False when the browser could not set it up.
    /// </summary>
    public Task<bool> ListenForKeysAsync()
    {
        return CallAsync("listenForKeys", false);
    }

    /// <summary>
    /// The window's width in rem; null when the browser could not tell it.
    /// </summary>
    public Task<double?> ViewportRemAsync()
    {
        return CallAsync<double?>("viewportRem", null);
    }

    /// <summary>
    /// Lets the handle be dragged: the panel follows the pointer, and <paramref name="target"/> hears the final width
    /// in rem through its <c>ResizedAsync</c> method. False when the browser could not set it up.
    /// </summary>
    public Task<bool> TrackResizeAsync<T>(ElementReference handle, DotNetObjectReference<T> target) where T : class
    {
        return CallAsync("trackResize", false, handle, target);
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

    private async Task<T> CallAsync<T>(string function, T fallback, params object?[] arguments)
    {
        try
        {
            _module ??= await js.InvokeAsync<IJSObjectReference>("import", ModulePath);
            return await _module.InvokeAsync<T>(function, arguments);
        }
        catch (Exception exception) when (exception is JSException or JSDisconnectedException
                                              or InvalidOperationException or TaskCanceledException)
        {
            // A script error may quote its arguments (stored values, a message body), so only its type is logged.
            logger.LogDebug("Script call {Function} failed with {ErrorType}", function, exception.GetType().Name);
            return fallback;
        }
    }
}
