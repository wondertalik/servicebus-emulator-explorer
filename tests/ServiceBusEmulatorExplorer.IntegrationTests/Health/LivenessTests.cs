using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using ServiceBusEmulatorExplorer.Health;
using ServiceBusEmulatorExplorer.IntegrationTests.Fixtures;

namespace ServiceBusEmulatorExplorer.IntegrationTests.Health;

public sealed class LivenessTests(ITestContextAccessor testContextAccessor)
{
    [Fact]
    public async Task Live_returns_200_with_json_and_does_not_need_the_emulator()
    {
        CancellationToken cancellationToken = testContextAccessor.Current.CancellationToken;
        await using WebApplicationFactory<Program> factory = ExplorerFactory.Create(new Dictionary<string, string?>
        {
            ["Emulator:Host"] = "emulator.invalid"
        });
        using HttpClient client = factory.CreateClient();

        using HttpResponseMessage response = await client.GetAsync("/health/live", cancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentType?.MediaType.ShouldBe("application/json");
        using JsonDocument json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        json.RootElement.GetProperty("status").GetString().ShouldBe("Healthy");
        json.RootElement.GetProperty("checks").EnumerateArray()
            .Select(check => check.GetProperty("name").GetString())
            .ShouldBe(["self"]);
    }

    [Fact]
    public async Task Probe_exits_0_against_the_running_app()
    {
        CancellationToken cancellationToken = testContextAccessor.Current.CancellationToken;
        int port = FreePort();
        await using WebApplicationFactory<Program> factory = ExplorerFactory.Create(new Dictionary<string, string?>
        {
            ["Explorer:HttpPort"] = port.ToString()
        });
        factory.UseKestrel();
        factory.StartServer();

        int exitCode = await SelfProbe.RunAsync(port, cancellationToken);

        exitCode.ShouldBe(0);
    }

    [Fact]
    public async Task Probe_exits_1_against_a_closed_port()
    {
        CancellationToken cancellationToken = testContextAccessor.Current.CancellationToken;

        int exitCode = await SelfProbe.RunAsync(FreePort(), cancellationToken);

        exitCode.ShouldBe(1);
    }

    private static int FreePort()
    {
        using TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint) listener.LocalEndpoint).Port;
    }
}
