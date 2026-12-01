using System.Collections;
using Microsoft.Extensions.Options;

namespace ServiceBusEmulatorExplorer.Configuration;

/// <summary>
/// Configuration layering, options registration and the Kestrel endpoint.
/// </summary>
public static class ExplorerConfigurationExtensions
{
    public const string ContainerVariable = "DOTNET_RUNNING_IN_CONTAINER";

    /// <summary>
    /// Adds the flat environment variables, validated options and the Kestrel port to the app builder.
    /// </summary>
    public static WebApplicationBuilder AddExplorerConfiguration(this WebApplicationBuilder builder,
        IDictionary environment)
    {
        builder.Configuration.AddFlatEnvironmentVariables(environment);
        builder.Services.AddExplorerOptions(builder.Configuration);
        bool inContainer = IsRunningInContainer(environment);
        builder.WebHost.ConfigureKestrel((context, kestrel) =>
        {
            ExplorerOptions explorer =
                kestrel.ApplicationServices.GetRequiredService<IOptions<ExplorerOptions>>().Value;
            if (inContainer)
            {
                kestrel.ListenAnyIP(explorer.HttpPort);
            }
            else
            {
                kestrel.ListenLocalhost(explorer.HttpPort);
            }
        });
        return builder;
    }

    /// <summary>
    /// True when the official .NET container images set <c>DOTNET_RUNNING_IN_CONTAINER=true</c>.
    /// </summary>
    public static bool IsRunningInContainer(IDictionary environment)
    {
        return string.Equals(environment[ContainerVariable] as string, "true", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Maps the flat variables (for example <c>EMULATOR_HOST</c>) onto their settings, above every earlier source.
    /// </summary>
    public static IConfigurationBuilder AddFlatEnvironmentVariables(this IConfigurationBuilder builder,
        IDictionary environment)
    {
        return builder.Add(new FlatEnvironmentVariablesSource(environment));
    }

    /// <summary>
    /// Binds the options records and validates them at startup.
    /// </summary>
    public static IServiceCollection AddExplorerOptions(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<EmulatorOptions>()
            .Bind(configuration.GetSection(EmulatorOptions.SectionName))
            .ValidateOnStart();
        services.AddOptions<ExplorerOptions>()
            .Bind(configuration.GetSection(ExplorerOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<EmulatorOptions>, EmulatorOptionsValidator>();
        services.AddSingleton<IValidateOptions<ExplorerOptions>, ExplorerOptionsValidator>();
        return services;
    }

    /// <summary>
    /// Reads the explorer's port without building the host, the same layering as the app.
    /// </summary>
    public static int ReadExplorerHttpPort(string contentRoot, IDictionary environment)
    {
        IConfiguration configuration = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(contentRoot, "appsettings.json"), optional: true)
            .AddEnvironmentVariables()
            .AddFlatEnvironmentVariables(environment)
            .Build();
        return configuration.GetValue<int>(ExplorerSettings.ExplorerHttpPort.Key);
    }

    private sealed class FlatEnvironmentVariablesSource(IDictionary environment) : IConfigurationSource
    {
        public IConfigurationProvider Build(IConfigurationBuilder builder)
        {
            return new FlatEnvironmentVariablesProvider(environment);
        }
    }

    private sealed class FlatEnvironmentVariablesProvider(IDictionary environment) : ConfigurationProvider
    {
        public override void Load()
        {
            foreach (ExplorerSetting setting in ExplorerSettings.All)
            {
                if (environment[setting.Variable] is string value)
                {
                    Data[setting.Key] = value;
                }
            }
        }
    }
}
