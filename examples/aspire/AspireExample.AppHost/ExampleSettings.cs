using Microsoft.Extensions.Configuration;

namespace AspireExample.AppHost;

/// <summary>
/// How the example runs the explorer.
/// </summary>
public enum ExplorerMode
{
    /// <summary>
    /// The published image from ghcr.io.
    /// </summary>
    Image,

    /// <summary>
    /// An image built from the repository's Dockerfile.
    /// </summary>
    Dockerfile,

    /// <summary>
    /// The explorer project, run from source on the host.
    /// </summary>
    Source
}

/// <summary>
/// The <c>Example</c> section of appsettings.json, also set by <c>Example__*</c> environment variables.
/// </summary>
public sealed record ExampleSettings
{
    public const string SectionName = "Example";

    public required ExplorerMode ExplorerMode { get; init; }

    public required bool ReadOnly { get; init; }

    public required bool McpEnabled { get; init; }

    public required bool PersistentEmulator { get; init; }

    /// <summary>
    /// Reads the section and stops with a message naming the setting when a value is not valid.
    /// </summary>
    public static ExampleSettings Read(IConfiguration configuration)
    {
        IConfigurationSection section = configuration.GetSection(SectionName);
        return new ExampleSettings
        {
            ExplorerMode = ReadMode(section),
            ReadOnly = ReadFlag(section, nameof(ReadOnly)),
            McpEnabled = ReadFlag(section, nameof(McpEnabled)),
            PersistentEmulator = ReadFlag(section, nameof(PersistentEmulator))
        };
    }

    private static ExplorerMode ReadMode(IConfigurationSection section)
    {
        string? value = section[nameof(ExplorerMode)];
        return value?.Trim().ToLowerInvariant() switch
        {
            null or "" or "image" => ExplorerMode.Image,
            "dockerfile" => ExplorerMode.Dockerfile,
            "source" => ExplorerMode.Source,
            _ => throw new InvalidOperationException(
                $"{SectionName}:{nameof(ExplorerMode)} must be image, dockerfile or source, got '{value}'")
        };
    }

    private static bool ReadFlag(IConfigurationSection section, string key)
    {
        string? value = section[key];
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        return bool.TryParse(value, out bool flag)
            ? flag
            : throw new InvalidOperationException($"{SectionName}:{key} must be true or false, got '{value}'");
    }
}
