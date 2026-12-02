using System.Net;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Logging;
using ServiceBusEmulatorExplorer.IntegrationTests.Fixtures;

namespace ServiceBusEmulatorExplorer.IntegrationTests.Mcp;

/// <summary>
/// The Host, Origin and token checks over HTTP, in front of the SDK. No emulator is needed.
/// </summary>
public sealed class McpRequestGuardTests(ITestContextAccessor testContextAccessor)
{
    // Invented for the tests; not a credential anywhere.
    private const string InventedToken = "test-only-token-8c1d5e9a2b7f4036a1e2d3c4b5a69788";

    private const string ToolsCall =
        """{"jsonrpc":"2.0","id":7,"method":"tools/call","params":{"name":"no_such_tool","arguments":{}}}""";

    private CancellationToken CancellationToken => testContextAccessor.Current.CancellationToken;

    [Fact]
    public async Task McpRequestGuard_refuses_a_foreign_host_while_the_ui_and_health_endpoints_still_answer()
    {
        await using WebApplicationFactory<Program> factory = Factory();
        using HttpClient http = factory.CreateClient();

        using HttpResponseMessage mcp = await SendAsync(http, "/mcp", host: "evil.example");
        using HttpResponseMessage home = await SendAsync(http, "/", HttpMethod.Get, "evil.example");
        using HttpResponseMessage live = await SendAsync(http, "/health/live", HttpMethod.Get, "evil.example");
        using HttpResponseMessage ready = await SendAsync(http, "/health/ready", HttpMethod.Get, "evil.example");
        using HttpResponseMessage readyLocal = await SendAsync(http, "/health/ready", HttpMethod.Get);

        mcp.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        home.StatusCode.ShouldBe(HttpStatusCode.OK);
        live.StatusCode.ShouldBe(HttpStatusCode.OK);
        // No emulator here, so readiness is 503 either way; the host makes no difference.
        ready.StatusCode.ShouldBe(readyLocal.StatusCode);
    }

    [Theory]
    [InlineData("localhost")]
    [InlineData("localhost:5400")]
    [InlineData("127.0.0.1:5400")]
    [InlineData("[::1]:5400")]
    public async Task McpRequestGuard_accepts_the_default_hosts_over_http(string host)
    {
        await using WebApplicationFactory<Program> factory = Factory();
        using HttpClient http = factory.CreateClient();

        using HttpResponseMessage response = await SendAsync(http, "/mcp", host: host);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task McpRequestGuard_accepts_a_service_name_added_through_the_setting()
    {
        await using WebApplicationFactory<Program> factory =
            Factory(new() { ["Explorer:McpAllowedHosts"] = "localhost;explorer" });
        using HttpClient http = factory.CreateClient();

        using HttpResponseMessage response = await SendAsync(http, "/mcp", host: "explorer:8080");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Theory]
    [InlineData("null", HttpStatusCode.Forbidden)]
    [InlineData("http://evil.example", HttpStatusCode.Forbidden)]
    [InlineData("http://localhost:3000", HttpStatusCode.OK)]
    [InlineData(null, HttpStatusCode.OK)]
    public async Task McpRequestGuard_checks_the_origin(string? origin, HttpStatusCode expected)
    {
        await using WebApplicationFactory<Program> factory = Factory();
        using HttpClient http = factory.CreateClient();

        using HttpResponseMessage response = await SendAsync(http, "/mcp", origin: origin);

        response.StatusCode.ShouldBe(expected);
    }

    [Fact]
    public async Task McpRequestGuard_with_a_token_answers_401_without_it_or_with_a_wrong_one()
    {
        await using WebApplicationFactory<Program> factory = Factory(new() { ["Explorer:McpToken"] = InventedToken });
        using HttpClient http = factory.CreateClient();

        using HttpResponseMessage missing = await SendAsync(http, "/mcp");
        using HttpResponseMessage wrong = await SendAsync(http, "/mcp", authorization: "Bearer wrong-token");
        using HttpResponseMessage query = await SendAsync(http, $"/mcp?access_token={InventedToken}");
        using HttpResponseMessage valid = await SendAsync(http, "/mcp", authorization: $"Bearer {InventedToken}");

        foreach (HttpResponseMessage refused in new[] { missing, wrong, query })
        {
            refused.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
            refused.Headers.WwwAuthenticate.ToString().ShouldBe("Bearer");
            (await refused.Content.ReadAsStringAsync(CancellationToken)).ShouldNotContain(InventedToken);
        }

        valid.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task McpRequestGuard_lets_the_sdk_client_in_with_the_token_and_not_without()
    {
        await using WebApplicationFactory<Program> factory = Factory(new() { ["Explorer:McpToken"] = InventedToken });

        await using (McpTestClient mcp = await McpTestClient.ConnectAsync(factory, CancellationToken,
                         token: InventedToken))
        {
            (await mcp.Client.ListToolsAsync(cancellationToken: CancellationToken)).ShouldNotBeEmpty();
        }

        HttpRequestException refused = await Should.ThrowAsync<HttpRequestException>(() =>
            McpTestClient.ConnectAsync(factory, CancellationToken));
        refused.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task McpRequestGuard_holds_a_bare_tools_call_without_handshake_to_the_same_checks()
    {
        await using WebApplicationFactory<Program> factory = Factory(new() { ["Explorer:McpToken"] = InventedToken });
        using HttpClient http = factory.CreateClient();

        using HttpResponseMessage noToken = await SendAsync(http, "/mcp", body: ToolsCall);
        using HttpResponseMessage foreignHost =
            await SendAsync(http, "/mcp", body: ToolsCall, host: "evil.example",
                authorization: $"Bearer {InventedToken}");
        using HttpResponseMessage nullOrigin =
            await SendAsync(http, "/mcp", body: ToolsCall, origin: "null", authorization: $"Bearer {InventedToken}");
        using HttpResponseMessage allowed =
            await SendAsync(http, "/mcp", body: ToolsCall, authorization: $"Bearer {InventedToken}");

        noToken.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        foreignHost.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        nullOrigin.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        // Past the guard the SDK answers; the tool does not exist, which is its protocol error.
        allowed.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await allowed.Content.ReadAsStringAsync(CancellationToken)).ShouldContain("-32602");
    }

    [Fact]
    public async Task McpRequestGuard_never_logs_the_token()
    {
        CapturingLoggerProvider capture = new();
        await using WebApplicationFactory<Program> factory = Factory(
            new() { ["Explorer:McpToken"] = InventedToken, ["Logging:LogLevel:Default"] = "Trace" },
            builder => builder.ConfigureLogging(logging => logging.AddProvider(capture)));
        using HttpClient http = factory.CreateClient();

        using HttpResponseMessage wrong = await SendAsync(http, "/mcp", authorization: "Bearer wrong-token");
        using HttpResponseMessage valid = await SendAsync(http, "/mcp", authorization: $"Bearer {InventedToken}");
        using HttpResponseMessage call =
            await SendAsync(http, "/mcp", body: ToolsCall, authorization: $"Bearer {InventedToken}");

        valid.StatusCode.ShouldBe(HttpStatusCode.OK);
        capture.Entries.ShouldContain(entry => entry.Message.Contains("bearer token missing or wrong"));
        capture.Entries.ShouldNotContain(entry => entry.Text.Contains(InventedToken));
    }

    private static WebApplicationFactory<Program> Factory(Dictionary<string, string?>? settings = null,
        Action<IWebHostBuilder>? configure = null)
    {
        // The emulator settings point at a closed port, so no test here can reach an emulator the developer runs.
        Dictionary<string, string?> all = new(settings ?? [])
        {
            ["Explorer:McpEnabled"] = "true",
            ["Emulator:Host"] = "127.0.0.1",
            ["Emulator:AmqpPort"] = "1",
            ["Emulator:HttpPort"] = "1"
        };
        return ExplorerFactory.Create(all, configure);
    }

    private async Task<HttpResponseMessage> SendAsync(HttpClient http, string path, HttpMethod? method = null,
        string? host = null, string? origin = null, string? authorization = null, string? body = null)
    {
        method ??= HttpMethod.Post;
        using HttpRequestMessage request = new(method, path);
        if (method == HttpMethod.Post)
        {
            request.Content = new StringContent(body ?? Initialize, Encoding.UTF8, "application/json");
            request.Headers.Accept.ParseAdd("application/json");
            request.Headers.Accept.ParseAdd("text/event-stream");
        }

        if (host is not null)
        {
            request.Headers.Host = host;
        }

        if (origin is not null)
        {
            request.Headers.TryAddWithoutValidation("Origin", origin);
        }

        if (authorization is not null)
        {
            request.Headers.TryAddWithoutValidation("Authorization", authorization);
        }

        return await http.SendAsync(request, CancellationToken);
    }

    private const string Initialize =
        """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"test","version":"1"}}}""";
}
