using Microsoft.Extensions.Options;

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
        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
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
