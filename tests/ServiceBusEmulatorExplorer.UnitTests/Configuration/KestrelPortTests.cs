using System.Collections;
using System.Net;
using System.Net.Sockets;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using ServiceBusEmulatorExplorer.Configuration;

namespace ServiceBusEmulatorExplorer.UnitTests.Configuration;

public sealed class KestrelPortTests(ITestContextAccessor testContextAccessor)
{
    [Fact]
    public async Task Explorer_http_port_wins_over_aspnetcore_urls()
    {
        CancellationToken cancellationToken = testContextAccessor.Current.CancellationToken;
        int urlsPort = FreePort();
        int explorerPort = FreePort();

        WebApplicationBuilder builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = "Testing",
            ContentRootPath = Path.GetDirectoryName(ConfigurationTestHost.AppSettingsPath)
        });
        builder.WebHost.UseUrls($"http://127.0.0.1:{urlsPort}");
        builder.AddExplorerConfiguration(new Hashtable { ["EXPLORER_HTTP_PORT"] = explorerPort.ToString() });

        await using WebApplication app = builder.Build();
        await app.StartAsync(cancellationToken);

        app.Urls.ShouldContain(url => new Uri(url.Replace("[::]", "localhost")).Port == explorerPort);
        app.Urls.ShouldNotContain(url => new Uri(url.Replace("[::]", "localhost")).Port == urlsPort);

        await app.StopAsync(cancellationToken);
    }

    [Fact]
    public async Task Outside_a_container_the_explorer_listens_on_localhost_only()
    {
        int port = FreePort();

        IReadOnlyList<string> urls = await StartedUrlsAsync(new Hashtable { ["EXPLORER_HTTP_PORT"] = port.ToString() });

        urls.ShouldBe([$"http://localhost:{port}"]);
    }

    [Fact]
    public async Task In_a_container_the_explorer_listens_on_every_interface()
    {
        int port = FreePort();

        IReadOnlyList<string> urls = await StartedUrlsAsync(new Hashtable
        {
            ["EXPLORER_HTTP_PORT"] = port.ToString(),
            ["DOTNET_RUNNING_IN_CONTAINER"] = "true"
        });

        urls.ShouldBe([$"http://[::]:{port}"]);
    }

    [Fact]
    public async Task Invalid_explorer_port_stops_startup()
    {
        CancellationToken cancellationToken = testContextAccessor.Current.CancellationToken;
        WebApplicationBuilder builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = "Testing",
            ContentRootPath = Path.GetDirectoryName(ConfigurationTestHost.AppSettingsPath)
        });
        builder.AddExplorerConfiguration(new Hashtable { ["EXPLORER_HTTP_PORT"] = "0" });

        Exception exception = await Should.ThrowAsync<Exception>(async () =>
        {
            await using WebApplication app = builder.Build();
            await app.StartAsync(cancellationToken);
        });

        exception.Message.ShouldContain("Explorer:HttpPort (EXPLORER_HTTP_PORT)");
    }

    private async Task<IReadOnlyList<string>> StartedUrlsAsync(Hashtable environment)
    {
        CancellationToken cancellationToken = testContextAccessor.Current.CancellationToken;
        WebApplicationBuilder builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = "Testing",
            ContentRootPath = Path.GetDirectoryName(ConfigurationTestHost.AppSettingsPath)
        });
        builder.AddExplorerConfiguration(environment);

        await using WebApplication app = builder.Build();
        await app.StartAsync(cancellationToken);
        string[] urls = [.. app.Urls];
        await app.StopAsync(cancellationToken);
        return urls;
    }

    private static int FreePort()
    {
        using TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint) listener.LocalEndpoint).Port;
    }
}
