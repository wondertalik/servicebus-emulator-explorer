using Azure.Messaging.ServiceBus;
using Azure.Messaging.ServiceBus.Administration;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ServiceBusEmulatorExplorer.Configuration;

namespace ServiceBusEmulatorExplorer.UnitTests.Configuration;

public sealed class ServiceBusClientExtensionsTests
{
    private static readonly EmulatorOptions Options = new()
        { Host = "emulator.test", AmqpPort = 5673, HttpPort = 5301 };

    [Fact]
    public async Task Service_bus_client_uses_amqp_over_tcp()
    {
        await using ServiceProvider services = BuildServices();

        ServiceBusClient client = services.GetRequiredService<ServiceBusClient>();

        client.TransportType.ShouldBe(ServiceBusTransportType.AmqpTcp);
        client.FullyQualifiedNamespace.ShouldBe("emulator.test");
    }

    [Fact]
    public async Task Clients_are_singletons()
    {
        await using ServiceProvider services = BuildServices();

        services.GetRequiredService<ServiceBusClient>().ShouldBeSameAs(services.GetRequiredService<ServiceBusClient>());
        services.GetRequiredService<ServiceBusAdministrationClient>()
            .ShouldBeSameAs(services.GetRequiredService<ServiceBusAdministrationClient>());
    }

    [Fact]
    public void Amqp_connection_string_targets_the_amqp_port_with_the_emulator_key()
    {
        EmulatorConnectionStrings.Amqp(Options).ShouldBe(
            "Endpoint=sb://emulator.test:5673;SharedAccessKeyName=RootManageSharedAccessKey;SharedAccessKey=SAS_KEY_VALUE;UseDevelopmentEmulator=true;");
    }

    [Fact]
    public void Admin_connection_string_targets_the_http_port_with_the_emulator_key()
    {
        EmulatorConnectionStrings.Admin(Options).ShouldBe(
            "Endpoint=sb://emulator.test:5301;SharedAccessKeyName=RootManageSharedAccessKey;SharedAccessKey=SAS_KEY_VALUE;UseDevelopmentEmulator=true;");
    }

    private static ServiceProvider BuildServices()
    {
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Emulator:Host"] = Options.Host,
                ["Emulator:AmqpPort"] = Options.AmqpPort.ToString(),
                ["Emulator:HttpPort"] = Options.HttpPort.ToString()
            })
            .Build();
        ServiceCollection services = new();
        services.AddExplorerOptions(configuration);
        services.AddEmulatorClients();
        return services.BuildServiceProvider();
    }
}
