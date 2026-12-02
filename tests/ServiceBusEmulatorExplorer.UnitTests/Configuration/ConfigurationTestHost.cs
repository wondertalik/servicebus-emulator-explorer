using System.Collections;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ServiceBusEmulatorExplorer.Configuration;

namespace ServiceBusEmulatorExplorer.UnitTests.Configuration;

/// <summary>
/// Builds configuration and options the way the app does, from explicit sources.
/// </summary>
internal static class ConfigurationTestHost
{
    public static string RepositoryRoot { get; } = FindRepositoryRoot();

    public static string AppSettingsPath { get; } = Path.Combine(
        RepositoryRoot,
        "src",
        "ServiceBusEmulatorExplorer",
        "appsettings.json");

    /// <summary>
    /// Layers appsettings.json, the standard keys (as the double-underscore environment form gives them)
    /// and the flat environment variables, lowest to highest.
    /// </summary>
    public static IConfiguration BuildConfiguration(
        IReadOnlyDictionary<string, string?>? standard = null,
        IReadOnlyDictionary<string, string>? flatEnvironment = null)
    {
        Hashtable environment = [];
        foreach ((string name, string value) in flatEnvironment ?? new Dictionary<string, string>())
        {
            environment[name] = value;
        }

        return new ConfigurationBuilder()
            .AddJsonFile(AppSettingsPath, optional: false)
            .AddInMemoryCollection(standard ?? new Dictionary<string, string?>())
            .AddFlatEnvironmentVariables(environment)
            .Build();
    }

    public static ServiceProvider BuildServices(IConfiguration configuration)
    {
        ServiceCollection services = new();
        services.AddExplorerOptions(configuration);
        return services.BuildServiceProvider();
    }

    public static EmulatorOptions Emulator(IConfiguration configuration)
    {
        using ServiceProvider services = BuildServices(configuration);
        return services.GetRequiredService<IOptions<EmulatorOptions>>().Value;
    }

    public static ExplorerOptions Explorer(IConfiguration configuration)
    {
        using ServiceProvider services = BuildServices(configuration);
        return services.GetRequiredService<IOptions<ExplorerOptions>>().Value;
    }

    private static string FindRepositoryRoot()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null &&
               !File.Exists(Path.Combine(directory.FullName, "ServiceBusEmulatorExplorer.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("Repository root not found");
    }
}
