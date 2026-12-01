using Azure.Messaging.ServiceBus;
using Azure.Messaging.ServiceBus.Administration;
using Microsoft.Extensions.Options;

namespace ServiceBusEmulatorExplorer.Configuration;

/// <summary>
/// Registers the one AMQP client and the admin client for the emulator.
/// </summary>
public static class ServiceBusClientExtensions
{
    public static IServiceCollection AddEmulatorClients(this IServiceCollection services)
    {
        services.AddSingleton(provider =>
        {
            EmulatorOptions emulator = provider.GetRequiredService<IOptions<EmulatorOptions>>().Value;
            return new ServiceBusAdministrationClient(EmulatorConnectionStrings.Admin(emulator));
        });
        services.AddSingleton(provider =>
        {
            EmulatorOptions emulator = provider.GetRequiredService<IOptions<EmulatorOptions>>().Value;
            return new ServiceBusClient(
                EmulatorConnectionStrings.Amqp(emulator),
                new ServiceBusClientOptions { TransportType = ServiceBusTransportType.AmqpTcp });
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
