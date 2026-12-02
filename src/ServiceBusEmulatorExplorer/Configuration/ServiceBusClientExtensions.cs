using Azure.Messaging.ServiceBus;
using Azure.Messaging.ServiceBus.Administration;
using Microsoft.Extensions.Options;

namespace ServiceBusEmulatorExplorer.Configuration;

/// <summary>
/// Registers the one AMQP client and the admin client for the emulator.
/// </summary>
public static class ServiceBusClientExtensions
{
    // A local emulator answers fast or not at all: fail within seconds instead of the SDK's minute-long default.
    private const int MaxRetries = 1;

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    public static IServiceCollection AddEmulatorClients(this IServiceCollection services)
    {
        services.AddSingleton(provider =>
        {
            EmulatorOptions emulator = provider.GetRequiredService<IOptions<EmulatorOptions>>().Value;
            ServiceBusAdministrationClientOptions adminOptions = new();
            adminOptions.Retry.MaxRetries = MaxRetries;
            adminOptions.Retry.NetworkTimeout = Timeout;
            return new ServiceBusAdministrationClient(EmulatorConnectionStrings.Admin(emulator), adminOptions);
        });
        services.AddSingleton(provider =>
        {
            EmulatorOptions emulator = provider.GetRequiredService<IOptions<EmulatorOptions>>().Value;
            return new ServiceBusClient(
                EmulatorConnectionStrings.Amqp(emulator),
                new ServiceBusClientOptions
                {
                    TransportType = ServiceBusTransportType.AmqpTcp,
                    RetryOptions = new ServiceBusRetryOptions { MaxRetries = MaxRetries, TryTimeout = Timeout }
                });
        });
        return services;
    }
}

/// <summary>
/// Connection strings for the emulator, built from the settings and its public static key.
/// </summary>
public static class EmulatorConnectionStrings
{
    public static string Amqp(EmulatorOptions emulator)
    {
        return Build(emulator.Host, emulator.AmqpPort);
    }

    public static string Admin(EmulatorOptions emulator)
    {
        return Build(emulator.Host, emulator.HttpPort);
    }

    private static string Build(string host, int port)
    {
        return
            $"Endpoint=sb://{host}:{port};SharedAccessKeyName=RootManageSharedAccessKey;SharedAccessKey=SAS_KEY_VALUE;UseDevelopmentEmulator=true;";
    }
}
