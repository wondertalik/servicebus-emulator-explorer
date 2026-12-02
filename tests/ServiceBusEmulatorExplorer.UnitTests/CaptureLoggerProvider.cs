using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace ServiceBusEmulatorExplorer.UnitTests;

/// <summary>
/// Keeps every log line at every level, with the exception text, so tests can assert what was written.
/// </summary>
public sealed class CaptureLoggerProvider : ILoggerProvider
{
    public ConcurrentQueue<string> Entries { get; } = new();

    public ILogger CreateLogger(string categoryName)
    {
        return new CaptureLogger(Entries);
    }

    public void Dispose()
    {
    }

    private sealed class CaptureLogger(ConcurrentQueue<string> entries) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull
        {
            return null;
        }

        public bool IsEnabled(LogLevel logLevel)
        {
            return true;
        }

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            entries.Enqueue(formatter(state, exception) + " " + exception);
        }
    }
}
