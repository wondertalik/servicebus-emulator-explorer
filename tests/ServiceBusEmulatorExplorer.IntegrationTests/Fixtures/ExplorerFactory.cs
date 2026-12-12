using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using ServiceBusEmulatorExplorer.Configuration;

namespace ServiceBusEmulatorExplorer.IntegrationTests.Fixtures;

/// <summary>
/// Creates the explorer app with settings layered above every other source.
/// </summary>
public static class ExplorerFactory
{
    /// <summary>
    /// Removes the explorer's flat variables from the test process, so that a developer's shell (for example an
    /// <c>EXPLORER_MCP_TOKEN</c> set for an MCP client) cannot change a setting a test leaves at its default.
    /// </summary>
    static ExplorerFactory()
    {
        foreach (ExplorerSetting setting in ExplorerSettings.All)
        {
            Environment.SetEnvironmentVariable(setting.Variable, null);
        }
    }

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
