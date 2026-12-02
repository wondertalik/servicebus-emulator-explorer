using System.ComponentModel;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using ServiceBusEmulatorExplorer.IntegrationTests.Fixtures;
using ServiceBusEmulatorExplorer.Mcp;
using ServiceBusEmulatorExplorer.Services;

namespace ServiceBusEmulatorExplorer.IntegrationTests.Mcp;

/// <summary>
/// What an agent sees when a tool fails, through the real filter pipeline. No emulator: the settings point at a
/// closed port.
/// </summary>
public sealed class ToolErrorFilterTests(ITestContextAccessor testContextAccessor)
{
    private static readonly Dictionary<string, string?> Settings = new()
    {
        ["Explorer:McpEnabled"] = "true",
        ["Emulator:Host"] = "127.0.0.1",
        ["Emulator:AmqpPort"] = "1",
        ["Emulator:HttpPort"] = "1"
    };

    private CancellationToken CancellationToken => testContextAccessor.Current.CancellationToken;

    [Fact]
    public async Task ToolErrorFilter_turns_an_unreachable_emulator_into_an_error_with_the_fix()
    {
        await using WebApplicationFactory<Program> factory = ExplorerFactory.Create(Settings);
        await using McpTestClient mcp = await McpTestClient.ConnectAsync(factory, CancellationToken);

        CallToolResult result = await mcp.CallAsync("list_entities", new Dictionary<string, object?>(),
            CancellationToken);

        McpTestClient.ErrorText(result).ShouldBe(
            "The emulator did not answer at 127.0.0.1 (AMQP port 1, HTTP port 1). Check that it is running, and " +
            "that EMULATOR_HOST, EMULATOR_AMQP_PORT and EMULATOR_HTTP_PORT point at it.");
    }

    [Theory]
    [InlineData("test_argument_error", "queue must not be empty.")]
    [InlineData("test_refusal", "The explorer runs in read-only mode for this test.")]
    public async Task ToolErrorFilter_returns_the_message_of_an_expected_failure_without_a_prefix(string tool,
        string message)
    {
        await using WebApplicationFactory<Program> factory = Factory(new CapturingLoggerProvider());
        await using McpTestClient mcp = await McpTestClient.ConnectAsync(factory, CancellationToken);

        CallToolResult result = await mcp.CallAsync(tool, new Dictionary<string, object?>(), CancellationToken);

        McpTestClient.ErrorText(result).ShouldBe(message);
    }

    [Fact]
    public async Task ToolErrorFilter_leaves_an_unexpected_failure_generic_for_the_client_and_logs_it()
    {
        CapturingLoggerProvider capture = new();
        await using WebApplicationFactory<Program> factory = Factory(capture);
        await using McpTestClient mcp = await McpTestClient.ConnectAsync(factory, CancellationToken);

        CallToolResult result = await mcp.CallAsync("test_bug", new Dictionary<string, object?>(), CancellationToken);

        McpTestClient.ErrorText(result).ShouldNotContain(FailingTools.Detail);
        capture.Entries.ShouldContain(entry =>
            entry.Level == LogLevel.Error && entry.Text.Contains(FailingTools.Detail));
    }

    private static WebApplicationFactory<Program> Factory(CapturingLoggerProvider capture)
    {
        return ExplorerFactory.Create(Settings, builder =>
        {
            builder.ConfigureLogging(logging => logging.AddProvider(capture));
            builder.ConfigureServices(services => services.AddMcpServer().WithTools<FailingTools>());
        });
    }

    /// <summary>
    /// Test-only tools that fail in each way the filter distinguishes.
    /// </summary>
    [McpServerToolType]
    public sealed class FailingTools
    {
        public const string Detail = "internal-detail-5e1f";

        [McpServerTool(Name = "test_argument_error", ReadOnly = true, Destructive = false, Idempotent = true,
            OpenWorld = false)]
        [Description("Fails with an argument error.")]
        public static string ArgumentError()
        {
            throw new ToolArgumentException("queue", "queue must not be empty.");
        }

        [McpServerTool(Name = "test_refusal", ReadOnly = true, Destructive = false, Idempotent = true,
            OpenWorld = false)]
        [Description("Fails with a refusal.")]
        public static string Refusal()
        {
            throw new WriteRefusedException(WriteRefusal.ReadOnly,
                "The explorer runs in read-only mode for this test.");
        }

        [McpServerTool(Name = "test_bug", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
        [Description("Fails unexpectedly.")]
        public static string Bug()
        {
            throw new InvalidOperationException(Detail);
        }
    }
}
