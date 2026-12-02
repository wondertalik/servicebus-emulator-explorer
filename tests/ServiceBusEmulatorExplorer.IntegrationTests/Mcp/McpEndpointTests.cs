using System.ComponentModel;
using System.Net;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using ServiceBusEmulatorExplorer.IntegrationTests.Fixtures;

namespace ServiceBusEmulatorExplorer.IntegrationTests.Mcp;

/// <summary>
/// The endpoint itself, without the emulator: mapping, transport mode, identity, protocol revisions and the log cap.
/// </summary>
public sealed class McpEndpointTests(ITestContextAccessor testContextAccessor)
{
    // The emulator settings point at a closed port, so no test here can reach an emulator the developer runs.
    private static readonly Dictionary<string, string?> Enabled = new()
    {
        ["Explorer:McpEnabled"] = "true",
        ["Emulator:Host"] = "127.0.0.1",
        ["Emulator:AmqpPort"] = "1",
        ["Emulator:HttpPort"] = "1"
    };

    private CancellationToken CancellationToken => testContextAccessor.Current.CancellationToken;

    [Fact]
    public async Task McpEndpoint_on_connects_and_lists_the_read_tools_with_the_server_identity()
    {
        await using WebApplicationFactory<Program> factory = ExplorerFactory.Create(Enabled);

        await using McpTestClient mcp = await McpTestClient.ConnectAsync(factory, CancellationToken);

        (await mcp.Client.ListToolsAsync(cancellationToken: CancellationToken)).Select(tool => tool.Name)
            .ShouldBe(McpTools.ReadToolNames, ignoreOrder: true);
        Implementation server = mcp.Client.ServerInfo.ShouldNotBeNull();
        server.Name.ShouldBe("servicebus-emulator-explorer");
        server.Version.ShouldBe(ReleaseVersion());
    }

    [Theory]
    [InlineData("2026-07-28")]
    [InlineData("2025-06-18")]
    public async Task McpEndpoint_serves_a_client_pinned_to_a_protocol_revision(string protocolVersion)
    {
        await using WebApplicationFactory<Program> factory = ExplorerFactory.Create(Enabled);

        await using McpTestClient mcp =
            await McpTestClient.ConnectAsync(factory, CancellationToken, protocolVersion);

        mcp.Client.NegotiatedProtocolVersion.ShouldBe(protocolVersion);
        CallToolResult result = await mcp.Client.CallToolAsync("list_entities",
            new Dictionary<string, object?> { ["includeCounts"] = false }, cancellationToken: CancellationToken);
        // No emulator here: the call completes as an error result, which is enough to prove the revision works.
        result.IsError.ShouldBe(true);
    }

    [Fact]
    public async Task McpEndpoint_off_by_default_answers_404()
    {
        await using WebApplicationFactory<Program> factory = ExplorerFactory.Create(new Dictionary<string, string?>());
        using HttpClient http = factory.CreateClient();

        using HttpResponseMessage response = await http.PostAsync("/mcp", InitializeBody(), CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await http.GetAsync("/health/live", CancellationToken)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task McpEndpoint_is_stateless_get_and_delete_answer_405_and_legacy_sse_is_not_mapped()
    {
        await using WebApplicationFactory<Program> factory = ExplorerFactory.Create(Enabled);
        using HttpClient http = factory.CreateClient();

        using HttpResponseMessage get = await http.GetAsync("/mcp", CancellationToken);
        using HttpResponseMessage delete = await http.DeleteAsync("/mcp", CancellationToken);
        using HttpResponseMessage sse = await http.GetAsync("/sse", CancellationToken);
        using HttpResponseMessage message = await http.PostAsync("/message", InitializeBody(), CancellationToken);
        using HttpRequestMessage post = new(HttpMethod.Post, "/mcp");
        post.Content = InitializeBody();
        post.Headers.Accept.ParseAdd("application/json");
        post.Headers.Accept.ParseAdd("text/event-stream");
        using HttpResponseMessage initialize = await http.SendAsync(post, CancellationToken);

        get.StatusCode.ShouldBe(HttpStatusCode.MethodNotAllowed);
        delete.StatusCode.ShouldBe(HttpStatusCode.MethodNotAllowed);
        // The SDK would serve GET /sse as an event stream and POST /message with 202; neither path is the SDK's.
        sse.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        sse.Content.Headers.ContentType?.MediaType.ShouldNotBe("text/event-stream");
        message.StatusCode.ShouldNotBe(HttpStatusCode.Accepted);
        (await message.Content.ReadAsStringAsync(CancellationToken)).ShouldNotContain("jsonrpc");
        initialize.StatusCode.ShouldBe(HttpStatusCode.OK);
        initialize.Headers.Contains("Mcp-Session-Id").ShouldBeFalse();
    }

    [Fact]
    public async Task McpEndpoint_log_cap_holds_when_configuration_sets_the_sdk_category_to_trace()
    {
        CapturingLoggerProvider capture = new();
        Dictionary<string, string?> settings = new(Enabled)
        {
            ["Logging:LogLevel:Default"] = "Trace",
            ["Logging:LogLevel:ModelContextProtocol.Server.McpServer"] = "Trace",
            ["Logging:Capture:LogLevel:ModelContextProtocol.Server.McpServer"] = "Trace"
        };
        await using WebApplicationFactory<Program> factory = ExplorerFactory.Create(settings, builder =>
        {
            builder.ConfigureLogging(logging => logging.AddProvider(capture));
            builder.ConfigureServices(services => services.AddMcpServer().WithTools<MarkerTools>());
        });
        await using McpTestClient mcp = await McpTestClient.ConnectAsync(factory, CancellationToken);

        CallToolResult result = await mcp.Client.CallToolAsync("test_marker", cancellationToken: CancellationToken);

        result.Content.OfType<TextContentBlock>().ShouldHaveSingleItem().Text.ShouldBe(MarkerTools.Marker);
        IReadOnlyList<CapturedLog> entries = capture.Entries;
        entries.ShouldContain(entry => entry.Level == LogLevel.Trace, "Trace must reach the provider at all");
        entries.ShouldContain(entry =>
            entry.Category.StartsWith("ModelContextProtocol") && entry.Level == LogLevel.Debug);
        entries.ShouldNotContain(entry =>
            entry.Category.StartsWith("ModelContextProtocol") && entry.Level < LogLevel.Debug);
        entries.ShouldNotContain(entry => entry.Text.Contains(MarkerTools.Marker));
    }

    private static StringContent InitializeBody()
    {
        return new StringContent(
            """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"test","version":"1"}}}""",
            Encoding.UTF8,
            "application/json");
    }

    private static string ReleaseVersion()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "version.txt")))
        {
            directory = directory.Parent;
        }

        return File.ReadAllText(Path.Combine(directory!.FullName, "version.txt")).Trim();
    }

    /// <summary>
    /// A test-only tool whose result is a marker string that must never reach a log.
    /// </summary>
    [McpServerToolType]
    public sealed class MarkerTools
    {
        public const string Marker = "log-cap-marker-3b9d61f0";

        [McpServerTool(Name = "test_marker", ReadOnly = true, Destructive = false, Idempotent = true,
            OpenWorld = false)]
        [Description("Returns a marker string.")]
        public static string GetMarker()
        {
            return Marker;
        }
    }
}
