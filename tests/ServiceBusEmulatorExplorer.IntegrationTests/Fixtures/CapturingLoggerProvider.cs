using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace ServiceBusEmulatorExplorer.IntegrationTests.Fixtures;

/// <summary>
/// Keeps every log entry that reaches it, formatted, with its category and level. Configuration can address it
/// as <c>Logging:Capture:LogLevel</c>.
/// </summary>
[ProviderAlias("Capture")]
public sealed class CapturingLoggerProvider : ILoggerProvider
{
    private readonly ConcurrentQueue<CapturedLog> _entries = new();

    public IReadOnlyList<CapturedLog> Entries => [.. _entries];

    /// <summary>
    /// Called for every entry on the thread that logs it, before the logging code goes on. A test uses it to act
    /// at an exact point of the work it watches.
    /// </summary>
    public Action<CapturedLog>? OnEntry { get; set; }

    /// <summary>
    /// Proves the capture was live at Trace while the entries were written: a test that asserts a value is absent
    /// from the log would otherwise pass with a capture that saw nothing. The SDK's categories are capped at
    /// Debug, so Trace is proven by another category and the SDK by a Debug entry.
    /// </summary>
    public void ShouldHaveCapturedAtTrace()
    {
        IReadOnlyList<CapturedLog> entries = Entries;
        entries.ShouldContain(entry => entry.Level == LogLevel.Trace, "Trace must reach the provider at all");
        entries.ShouldContain(
            entry => entry.Category.StartsWith("ModelContextProtocol") && entry.Level == LogLevel.Debug,
            "the SDK's Debug entries must reach the provider");
        entries.ShouldContain(
            entry => entry.Category.StartsWith("ServiceBusEmulatorExplorer.Mcp.") &&
                     entry.Level == LogLevel.Information,
            "the tool's own log line must reach the provider");
    }

    public ILogger CreateLogger(string categoryName)
    {
        return new CapturingLogger(categoryName, _entries, this);
    }

    public void Dispose()
    {
    }

    private sealed class CapturingLogger(
        string category,
        ConcurrentQueue<CapturedLog> entries,
        CapturingLoggerProvider owner) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull
        {
            return null;
        }

        public bool IsEnabled(LogLevel logLevel)
        {
            return logLevel != LogLevel.None;
        }

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            CapturedLog entry = new(category, logLevel, formatter(state, exception), exception?.ToString());
            entries.Enqueue(entry);
            owner.OnEntry?.Invoke(entry);
        }
    }
}

/// <summary>
/// One captured log entry.
/// </summary>
public sealed record CapturedLog(string Category, LogLevel Level, string Message, string? Exception)
{
    /// <summary>
    /// Message and exception text, for searching a value anywhere in the entry.
    /// </summary>
    public string Text => Exception is null ? Message : $"{Message}\n{Exception}";
}
