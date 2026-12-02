using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol;
using ServiceBusEmulatorExplorer.IntegrationTests.Fixtures;
using ServiceBusEmulatorExplorer.Models;
using ServiceBusEmulatorExplorer.Services;

namespace ServiceBusEmulatorExplorer.IntegrationTests.Mcp;

/// <summary>
/// Read-only mode: the write tools do not exist for the MCP server, and the service refuses writes on its own.
/// </summary>
[Collection(EmulatorCollection.Name)]
public sealed class McpReadOnlyTests(EmulatorFixture fixture, ITestContextAccessor testContextAccessor)
{
    private CancellationToken CancellationToken => testContextAccessor.Current.CancellationToken;

    [Fact]
    public async Task McpReadOnly_lists_only_the_two_read_tools()
    {
        await using WebApplicationFactory<Program> factory = ReadOnlyFactory();
        await using McpTestClient mcp = await McpTestClient.ConnectAsync(factory, CancellationToken);

        (await mcp.Client.ListToolsAsync(cancellationToken: CancellationToken)).Select(tool => tool.Name)
            .ShouldBe(McpTools.ReadToolNames, ignoreOrder: true);
    }

    [Theory]
    [MemberData(nameof(WriteTools))]
    public async Task McpReadOnly_a_direct_call_of_a_write_tool_is_the_unknown_tool_protocol_error(string tool)
    {
        await using WebApplicationFactory<Program> factory = ReadOnlyFactory();
        await using McpTestClient mcp = await McpTestClient.ConnectAsync(factory, CancellationToken);

        McpProtocolException error = await Should.ThrowAsync<McpProtocolException>(() =>
            mcp.CallAsync(tool, new Dictionary<string, object?> { ["queue"] = "mcp-send", ["body"] = "{}" },
                CancellationToken));

        error.ErrorCode.ShouldBe(McpErrorCode.InvalidParams);
        error.Message.ShouldContain("Unknown tool");
    }

    public static TheoryData<string> WriteTools => [.. McpTools.WriteToolNames];

    [Fact]
    public async Task McpReadOnly_the_service_behind_the_tools_still_refuses_writes()
    {
        await using WebApplicationFactory<Program> factory = ReadOnlyFactory();
        IMessageService messages = factory.Services.GetRequiredService<IMessageService>();

        WriteRefusedException refused = await Should.ThrowAsync<WriteRefusedException>(() =>
            messages.SendAsync(SendTarget.Queue("mcp-send"), new OutgoingMessage { Body = "{}" }, CancellationToken));

        refused.Reason.ShouldBe(WriteRefusal.ReadOnly);
    }

    private WebApplicationFactory<Program> ReadOnlyFactory()
    {
        return fixture.CreateFactory(new Dictionary<string, string?>
        {
            ["Explorer:McpEnabled"] = "true",
            ["Explorer:ReadOnly"] = "true"
        });
    }
}
