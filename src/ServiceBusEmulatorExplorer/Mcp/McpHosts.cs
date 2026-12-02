namespace ServiceBusEmulatorExplorer.Mcp;

/// <summary>
/// The host list of <c>Explorer:McpAllowedHosts</c>: host names compared without port and without case.
/// </summary>
public static class McpHosts
{
    /// <summary>
    /// Splits the setting on <c>;</c>. An entry written with a port keeps only its host.
    /// </summary>
    public static IReadOnlySet<string> Parse(string? setting)
    {
        return (setting ?? "")
            .Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(entry => new HostString(entry).Host)
            .Where(host => host.Length > 0)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }
}
