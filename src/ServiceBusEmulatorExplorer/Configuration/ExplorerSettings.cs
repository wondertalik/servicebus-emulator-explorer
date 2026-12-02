namespace ServiceBusEmulatorExplorer.Configuration;

/// <summary>
/// A configuration key and the flat environment variable that overrides it.
/// </summary>
public sealed record ExplorerSetting(string Key, string Variable)
{
    /// <summary>
    /// Names the setting in messages, for example <c>Emulator:Host (EMULATOR_HOST)</c>.
    /// </summary>
    public override string ToString()
    {
        return $"{Key} ({Variable})";
    }
}

/// <summary>
/// Every setting of the explorer with its flat environment variable.
/// </summary>
public static class ExplorerSettings
{
    public static readonly ExplorerSetting EmulatorHost = new("Emulator:Host", "EMULATOR_HOST");

    public static readonly ExplorerSetting EmulatorAmqpPort = new("Emulator:AmqpPort", "EMULATOR_AMQP_PORT");

    public static readonly ExplorerSetting EmulatorHttpPort = new("Emulator:HttpPort", "EMULATOR_HTTP_PORT");

    public static readonly ExplorerSetting ExplorerHttpPort = new("Explorer:HttpPort", "EXPLORER_HTTP_PORT");

    public static readonly ExplorerSetting ExplorerReadOnly = new("Explorer:ReadOnly", "EXPLORER_READONLY");

    public static readonly ExplorerSetting ExplorerRefreshSeconds =
        new("Explorer:RefreshSeconds", "EXPLORER_REFRESH_SECONDS");

    public static readonly ExplorerSetting ExplorerMcpEnabled = new("Explorer:McpEnabled", "EXPLORER_MCP_ENABLED");

    public static readonly ExplorerSetting ExplorerMcpToken = new("Explorer:McpToken", "EXPLORER_MCP_TOKEN");

    public static readonly ExplorerSetting ExplorerMcpAllowedHosts =
        new("Explorer:McpAllowedHosts", "EXPLORER_MCP_ALLOWED_HOSTS");

    public static IReadOnlyList<ExplorerSetting> All { get; } =
    [
        EmulatorHost,
        EmulatorAmqpPort,
        EmulatorHttpPort,
        ExplorerHttpPort,
        ExplorerReadOnly,
        ExplorerRefreshSeconds,
        ExplorerMcpEnabled,
        ExplorerMcpToken,
        ExplorerMcpAllowedHosts
    ];
}
