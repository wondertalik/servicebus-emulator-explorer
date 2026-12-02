using System.Collections.Concurrent;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ServiceBusEmulatorExplorer.Mcp;

namespace ServiceBusEmulatorExplorer.UnitTests.Mcp;

public sealed class McpLoggingTests
{
    private const string SdkCategory = "ModelContextProtocol.Server.McpServer";

    [Fact]
    public void Log_cap_drops_trace_of_the_sdk_category_even_when_configuration_sets_it_to_trace()
    {
        (ILoggerFactory factory, ConcurrentQueue<(string Category, LogLevel Level, string Message)> captured) =
            Build(new Dictionary<string, string?>
            {
                ["Logging:LogLevel:Default"] = "Trace",
                ["Logging:LogLevel:" + SdkCategory] = "Trace",
                ["Logging:Capture:LogLevel:" + SdkCategory] = "Trace"
            });
        using (factory)
        {
            ILogger sdk = factory.CreateLogger(SdkCategory);
            ILogger own = factory.CreateLogger("ServiceBusEmulatorExplorer.Services.MessageService");

            sdk.LogTrace("sdk-trace-marker");
            sdk.LogDebug("sdk-debug-marker");
            own.LogTrace("own-trace-marker");

            sdk.IsEnabled(LogLevel.Trace).ShouldBeFalse();
            sdk.IsEnabled(LogLevel.Debug).ShouldBeTrue();
            captured.Select(entry => entry.Message).ShouldBe(["sdk-debug-marker", "own-trace-marker"]);
        }
    }

    [Theory]
    [InlineData("ModelContextProtocol", true)]
    [InlineData("ModelContextProtocol.Server.McpServer", true)]
    [InlineData("ModelContextProtocol.AspNetCore.StreamableHttpHandler", true)]
    [InlineData("ServiceBusEmulatorExplorer.Mcp.McpEndpoint", false)]
    [InlineData("Microsoft.AspNetCore.Routing", false)]
    public void Log_cap_applies_to_the_sdk_categories_only(string category, bool capped)
    {
        McpLogging.IsCapped(category).ShouldBe(capped);
    }

    private static (ILoggerFactory, ConcurrentQueue<(string, LogLevel, string)>) Build(
        IReadOnlyDictionary<string, string?> settings)
    {
        IConfiguration configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        CaptureProvider capture = new();
        ServiceCollection services = new();
        services.AddLogging(logging =>
        {
            logging.AddConfiguration(configuration.GetSection("Logging"));
            logging.AddProvider(capture);
        });
        services.AddMcpLogCap();
        ServiceProvider provider = services.BuildServiceProvider();
        return (new OwningFactory(provider), capture.Entries);
    }

    /// <summary>
    /// Disposes the service provider together with the factory it hands out.
    /// </summary>
    private sealed class OwningFactory(ServiceProvider provider) : ILoggerFactory
    {
        private readonly ILoggerFactory _inner = provider.GetRequiredService<ILoggerFactory>();

        public ILogger CreateLogger(string categoryName)
        {
            return _inner.CreateLogger(categoryName);
        }

        public void AddProvider(ILoggerProvider loggerProvider)
        {
            _inner.AddProvider(loggerProvider);
        }

        public void Dispose()
        {
            provider.Dispose();
        }
    }

    [ProviderAlias("Capture")]
    private sealed class CaptureProvider : ILoggerProvider
    {
        public ConcurrentQueue<(string, LogLevel, string)> Entries { get; } = new();

        public ILogger CreateLogger(string categoryName)
        {
            return new CaptureLogger(categoryName, Entries);
        }

        public void Dispose()
        {
        }
    }

    private sealed class CaptureLogger(string category, ConcurrentQueue<(string, LogLevel, string)> entries) : ILogger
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
            entries.Enqueue((category, logLevel, formatter(state, exception)));
        }
    }
}
