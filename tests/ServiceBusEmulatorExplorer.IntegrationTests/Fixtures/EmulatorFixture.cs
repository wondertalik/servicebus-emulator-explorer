using Azure.Messaging.ServiceBus;
using Microsoft.AspNetCore.Mvc.Testing;
using Testcontainers.ServiceBus;

namespace ServiceBusEmulatorExplorer.IntegrationTests.Fixtures;

/// <summary>
/// One emulator container for the assembly, the explorer app pointed at it, and the single test-side client.
/// </summary>
public sealed class EmulatorFixture : IAsyncLifetime
{
    public const string Image = "mcr.microsoft.com/azure-messaging/servicebus-emulator:2.0.1";

    public const int AmqpPort = 5672;

    public const int HttpPort = 5300;

    private readonly ServiceBusContainer _container = new ServiceBusBuilder(Image)
        .WithAcceptLicenseAgreement(true)
        .WithConfig(Path.Combine(AppContext.BaseDirectory, "emulator-config.json"))
        .Build();

    private WebApplicationFactory<Program>? _factory;

    private ServiceBusClient? _client;

    /// <summary>
    /// The explorer app configured to reach the emulator container.
    /// </summary>
    public WebApplicationFactory<Program> Factory =>
        _factory ?? throw new InvalidOperationException("Fixture not started");

    /// <summary>
    /// The one test-side client: seeds and reads messages for the tests.
    /// </summary>
    public ServiceBusClient Client => _client ?? throw new InvalidOperationException("Fixture not started");

    public async ValueTask InitializeAsync()
    {
        await _container.StartAsync();

        _factory = ExplorerFactory.Create(new Dictionary<string, string?>
        {
            ["Emulator:Host"] = _container.Hostname,
            ["Emulator:AmqpPort"] = _container.GetMappedPublicPort(AmqpPort).ToString(),
            ["Emulator:HttpPort"] = _container.GetMappedPublicPort(HttpPort).ToString()
        });
        _client = new ServiceBusClient(
            _container.GetConnectionString(),
            new ServiceBusClientOptions { TransportType = ServiceBusTransportType.AmqpTcp });
    }

    public async ValueTask DisposeAsync()
    {
        if (_client is not null)
        {
            await _client.DisposeAsync();
        }

        if (_factory is not null)
        {
            await _factory.DisposeAsync();
        }

        await _container.DisposeAsync();
    }
}

/// <summary>
/// Shares the emulator fixture; classes in this collection run one after another.
/// </summary>
[CollectionDefinition(Name)]
public sealed class EmulatorCollection : ICollectionFixture<EmulatorFixture>
{
    public const string Name = "Emulator";
}
