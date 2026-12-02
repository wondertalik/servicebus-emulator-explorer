using ServiceBusEmulatorExplorer.Configuration;

namespace ServiceBusEmulatorExplorer.UnitTests;

/// <summary>
/// Explorer options for tests that do not care about most settings.
/// </summary>
internal static class TestOptions
{
    public static ExplorerOptions Explorer(bool readOnly = false, int refreshSeconds = 5)
    {
        return new ExplorerOptions
        {
            HttpPort = 8390,
            ReadOnly = readOnly,
            RefreshSeconds = refreshSeconds,
            McpEnabled = false,
            McpToken = "",
            McpAllowedHosts = "localhost;127.0.0.1;[::1]"
        };
    }
}
