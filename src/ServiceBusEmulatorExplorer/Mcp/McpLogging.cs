using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ServiceBusEmulatorExplorer.Mcp;

/// <summary>
/// Keeps the MCP SDK's log categories at Debug or above. At Trace the SDK logs complete tool results, which include
/// message bodies. Filter rules cannot guarantee this, because the most specific configured rule wins, so the cap
/// sits in the logger factory itself, beneath every rule and provider.
/// </summary>
public static class McpLogging
{
    /// <summary>
    /// Prefix of every log category of the SDK.
    /// </summary>
    public const string CategoryPrefix = "ModelContextProtocol";

    /// <summary>
    /// Lowest level the SDK categories may log at.
    /// </summary>
    public const LogLevel Minimum = LogLevel.Debug;

    /// <summary>
    /// Replaces the logger factory with one that caps the SDK categories.
    /// </summary>
    public static IServiceCollection AddMcpLogCap(this IServiceCollection services)
    {
        services.Replace(ServiceDescriptor.Singleton<ILoggerFactory>(provider =>
            new CappedLoggerFactory(ActivatorUtilities.CreateInstance<LoggerFactory>(provider))));
        return services;
    }

    /// <summary>
    /// True for a category of the SDK.
    /// </summary>
    public static bool IsCapped(string categoryName)
    {
        return categoryName.StartsWith(CategoryPrefix, StringComparison.Ordinal);
    }

    private sealed class CappedLoggerFactory(ILoggerFactory inner) : ILoggerFactory
    {
        public ILogger CreateLogger(string categoryName)
        {
            ILogger logger = inner.CreateLogger(categoryName);
            return IsCapped(categoryName) ? new CappedLogger(logger) : logger;
        }

        public void AddProvider(ILoggerProvider provider)
        {
            inner.AddProvider(provider);
        }

        public void Dispose()
        {
            inner.Dispose();
        }
    }

    private sealed class CappedLogger(ILogger inner) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull
        {
            return inner.BeginScope(state);
        }

        public bool IsEnabled(LogLevel logLevel)
        {
            return logLevel >= Minimum && inner.IsEnabled(logLevel);
        }

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (logLevel >= Minimum)
            {
                inner.Log(logLevel, eventId, state, exception, formatter);
            }
        }
    }
}
