using Microsoft.Extensions.Options;
using ServiceBusEmulatorExplorer.Mcp;

namespace ServiceBusEmulatorExplorer.Configuration;

/// <summary>
/// Checks the emulator settings; every failure names the setting and its variable.
/// </summary>
public sealed class EmulatorOptionsValidator : IValidateOptions<EmulatorOptions>
{
    public ValidateOptionsResult Validate(string? name, EmulatorOptions options)
    {
        List<string> failures = [];
        if (string.IsNullOrWhiteSpace(options.Host))
        {
            failures.Add($"{ExplorerSettings.EmulatorHost} must not be empty");
        }

        OptionsRules.Port(failures, ExplorerSettings.EmulatorAmqpPort, options.AmqpPort);
        OptionsRules.Port(failures, ExplorerSettings.EmulatorHttpPort, options.HttpPort);
        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}

/// <summary>
/// Checks the explorer settings; every failure names the setting and its variable.
/// </summary>
public sealed class ExplorerOptionsValidator : IValidateOptions<ExplorerOptions>
{
    public ValidateOptionsResult Validate(string? name, ExplorerOptions options)
    {
        List<string> failures = [];
        OptionsRules.Port(failures, ExplorerSettings.ExplorerHttpPort, options.HttpPort);
        OptionsRules.Range(failures, ExplorerSettings.ExplorerRefreshSeconds, options.RefreshSeconds, 1, 3600);
        // The token value is never part of a message, only its length.
        if (options.McpToken.Length is > 0 and < MinimumMcpTokenLength)
        {
            failures.Add(
                $"{ExplorerSettings.ExplorerMcpToken} must be at least {MinimumMcpTokenLength} characters when set, got {options.McpToken.Length}; generate one with: openssl rand -hex 32");
        }

        if (options.McpToken.Length > 0 && options.McpToken != options.McpToken.Trim())
        {
            failures.Add(
                $"{ExplorerSettings.ExplorerMcpToken} must not start or end with whitespace: header values are trimmed, so no request could ever match it");
        }

        if (McpHosts.Parse(options.McpAllowedHosts).Count == 0)
        {
            failures.Add($"{ExplorerSettings.ExplorerMcpAllowedHosts} must name at least one host");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    public const int MinimumMcpTokenLength = 32;
}

internal static class OptionsRules
{
    public static void Port(List<string> failures, ExplorerSetting setting, int value)
    {
        Range(failures, setting, value, 1, 65535);
    }

    public static void Range(List<string> failures, ExplorerSetting setting, int value, int min, int max)
    {
        if (value < min || value > max)
        {
            failures.Add($"{setting} must be between {min} and {max}, got {value}");
        }
    }
}
