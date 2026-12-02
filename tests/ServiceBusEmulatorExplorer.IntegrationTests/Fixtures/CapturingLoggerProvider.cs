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

    public ILogger CreateLogger(string categoryName)
    {
        return new CapturingLogger(categoryName, _entries);
    }

    public void Dispose()
    {
    }

    private sealed class CapturingLogger(string category, ConcurrentQueue<CapturedLog> entries) : ILogger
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
            entries.Enqueue(new CapturedLog(category, logLevel, formatter(state, exception), exception?.ToString()));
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
