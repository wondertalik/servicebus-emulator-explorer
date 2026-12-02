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
}
