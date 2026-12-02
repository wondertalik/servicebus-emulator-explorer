using System.Collections;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using ServiceBusEmulatorExplorer.Configuration;
using ServiceBusEmulatorExplorer.Health;
using ServiceBusEmulatorExplorer.UnitTests.Configuration;

namespace ServiceBusEmulatorExplorer.UnitTests.Health;

public sealed class SelfProbeTests(ITestContextAccessor testContextAccessor)
{
    [Fact]
    public void Healthcheck_argument_is_recognised()
    {
        SelfProbe.IsRequested(["--healthcheck"]).ShouldBeTrue();
        SelfProbe.IsRequested([]).ShouldBeFalse();
        SelfProbe.IsRequested(["--urls", "http://localhost:1"]).ShouldBeFalse();
    }

    [Fact]
    public async Task Probe_against_a_closed_port_exits_1_within_3_seconds()
    {
        CancellationToken cancellationToken = testContextAccessor.Current.CancellationToken;
        int closedPort = ClosedPort();
        Stopwatch stopwatch = Stopwatch.StartNew();

        int exitCode = await SelfProbe.RunAsync(closedPort, cancellationToken);

        exitCode.ShouldBe(1);
        stopwatch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(3));
    }

    [Fact]
    public void Probe_reads_the_port_from_appsettings_json()
    {
        string contentRoot = Path.GetDirectoryName(ConfigurationTestHost.AppSettingsPath)!;

        ExplorerConfigurationExtensions.ReadExplorerHttpPort(contentRoot, new Hashtable()).ShouldBe(8080);
    }

    [Fact]
    public void Probe_reads_the_port_from_the_flat_variable()
    {
        string contentRoot = Path.GetDirectoryName(ConfigurationTestHost.AppSettingsPath)!;

        ExplorerConfigurationExtensions
            .ReadExplorerHttpPort(contentRoot, new Hashtable { ["EXPLORER_HTTP_PORT"] = "9090" })
            .ShouldBe(9090);
    }

    private static int ClosedPort()
    {
        using TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint) listener.LocalEndpoint).Port;
    }
}
