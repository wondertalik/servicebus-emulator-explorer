using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace ServiceBusEmulatorExplorer.IntegrationTests.Fixtures;

/// <summary>
/// Creates the explorer app with settings layered above every other source.
/// </summary>
public static class ExplorerFactory
{
    /// <summary>
    /// <paramref name="configure"/> adds test-only services or log providers.
    /// </summary>
    public static WebApplicationFactory<Program> Create(IReadOnlyDictionary<string, string?> settings,
        Action<IWebHostBuilder>? configure = null)
    {
        return new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(settings));
            configure?.Invoke(builder);
        });
    }
}
