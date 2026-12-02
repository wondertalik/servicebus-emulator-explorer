namespace ServiceBusEmulatorExplorer.Configuration;

/// <summary>
/// How the explorer itself runs.
/// </summary>
public sealed record ExplorerOptions
{
    public const string SectionName = "Explorer";

    /// <summary>
    /// Port the explorer listens on.
    /// </summary>
    public required int HttpPort { get; init; }

    /// <summary>
    /// Hides send, re-send and purge.
    /// </summary>
    public required bool ReadOnly { get; init; }

    /// <summary>
    /// Auto-refresh interval for counts, in seconds.
    /// </summary>
    public required int RefreshSeconds { get; init; }

    /// <summary>
    /// Maps the MCP endpoint at <c>/mcp</c>; when false the route does not exist.
    /// </summary>
    public required bool McpEnabled { get; init; }

    /// <summary>
    /// When not empty, every MCP request must carry <c>Authorization: Bearer</c> with this value.
    /// </summary>
    public required string McpToken { get; init; }

    /// <summary>
    /// Host names, separated by <c>;</c>, accepted in the <c>Host</c> and <c>Origin</c> headers of MCP requests.
    /// </summary>
    public required string McpAllowedHosts { get; init; }
}
