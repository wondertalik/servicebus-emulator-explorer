using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using Azure.Messaging.ServiceBus;
using Azure.Messaging.ServiceBus.Administration;
using Bogus;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using ServiceBusEmulatorExplorer.IntegrationTests.Fixtures;

namespace ServiceBusEmulatorExplorer.IntegrationTests.Health;

[Collection(EmulatorCollection.Name)]
public sealed class ReadinessTests(EmulatorFixture fixture, ITestContextAccessor testContextAccessor)
{
    private readonly Faker _faker = new() { Random = new Randomizer(20261201) };

    [Fact]
    public async Task Ready_is_healthy_when_the_emulator_answers_and_lists_queues()
    {
        CancellationToken cancellationToken = testContextAccessor.Current.CancellationToken;
        using HttpClient client = fixture.Factory.CreateClient();

        using HttpResponseMessage response = await client.GetAsync("/health/ready", cancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        using JsonDocument json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        json.RootElement.GetProperty("status").GetString().ShouldBe("Healthy");
        JsonElement check = json.RootElement.GetProperty("checks").EnumerateArray().ShouldHaveSingleItem();
        check.GetProperty("name").GetString().ShouldBe("emulator");
        check.GetProperty("status").GetString().ShouldBe("Healthy");
    }

    [Fact]
    public async Task Ready_is_503_with_the_failing_check_when_the_emulator_is_unreachable_while_live_stays_200()
    {
        CancellationToken cancellationToken = testContextAccessor.Current.CancellationToken;
        await using WebApplicationFactory<Program> factory = ExplorerFactory.Create(new Dictionary<string, string?>
        {
            ["Emulator:Host"] = "127.0.0.1",
            ["Emulator:HttpPort"] = ClosedPort().ToString()
        });
        using HttpClient client = factory.CreateClient();

        using HttpResponseMessage ready = await client.GetAsync("/health/ready", cancellationToken);
        using HttpResponseMessage live = await client.GetAsync("/health/live", cancellationToken);

        ready.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        live.StatusCode.ShouldBe(HttpStatusCode.OK);
        using JsonDocument json = JsonDocument.Parse(await ready.Content.ReadAsStringAsync(cancellationToken));
        json.RootElement.GetProperty("status").GetString().ShouldBe("Unhealthy");
        JsonElement check = json.RootElement.GetProperty("checks")[0];
        check.GetProperty("name").GetString().ShouldBe("emulator");
        check.GetProperty("status").GetString().ShouldBe("Unhealthy");
        check.GetProperty("description").GetString().ShouldNotBeNullOrWhiteSpace();
        check.GetProperty("error").GetString().ShouldNotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task Readiness_fixture_emulator_runs_the_test_config()
    {
        CancellationToken cancellationToken = testContextAccessor.Current.CancellationToken;
        ServiceBusAdministrationClient admin =
            fixture.Factory.Services.GetRequiredService<ServiceBusAdministrationClient>();

        List<string> queues = [];
        await foreach (QueueProperties queue in admin.GetQueuesAsync(cancellationToken))
        {
            queues.Add(queue.Name);
        }

        queues.Order().ShouldBe(EmulatorConfig.QueueNames.Order());
        (await admin.SubscriptionExistsAsync("fixture-topic", "fixture-subscription", cancellationToken)).Value
            .ShouldBeTrue();
    }

    [Fact]
    public async Task Readiness_fixture_client_and_app_client_reach_the_same_queue_over_amqp()
    {
        CancellationToken cancellationToken = testContextAccessor.Current.CancellationToken;
        string body = _faker.Lorem.Sentence();
        await using ServiceBusSender sender = fixture.Client.CreateSender("fixture-queue");
        await sender.SendMessageAsync(new ServiceBusMessage(body), cancellationToken);

        ServiceBusClient appClient = fixture.Factory.Services.GetRequiredService<ServiceBusClient>();
        await using ServiceBusReceiver receiver = appClient.CreateReceiver("fixture-queue");
        IReadOnlyList<ServiceBusReceivedMessage> peeked =
            await receiver.PeekMessagesAsync(100, cancellationToken: cancellationToken);

        appClient.TransportType.ShouldBe(ServiceBusTransportType.AmqpTcp);
        peeked.Select(message => message.Body.ToString()).ShouldContain(body);
    }

    private static int ClosedPort()
    {
        using TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint) listener.LocalEndpoint).Port;
    }
}
