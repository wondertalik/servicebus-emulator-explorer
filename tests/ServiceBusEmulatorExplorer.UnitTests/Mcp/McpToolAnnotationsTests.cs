using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using ServiceBusEmulatorExplorer.Mcp;

namespace ServiceBusEmulatorExplorer.UnitTests.Mcp;

/// <summary>
/// Every tool the app registers, as the SDK will describe it to clients.
/// </summary>
public sealed class McpToolAnnotationsTests
{
    [Fact]
    public void Every_registered_tool_sets_all_four_hints_is_closed_world_and_has_an_output_schema()
    {
        IReadOnlyList<Tool> tools = RegisteredTools();

        tools.ShouldNotBeEmpty();
        tools.ShouldAllBe(tool => tool.Annotations != null
                                  && tool.Annotations.ReadOnlyHint != null
                                  && tool.Annotations.DestructiveHint != null
                                  && tool.Annotations.IdempotentHint != null
                                  && tool.Annotations.OpenWorldHint == false
                                  && tool.OutputSchema != null
                                  && !string.IsNullOrWhiteSpace(tool.Title)
                                  && !string.IsNullOrWhiteSpace(tool.Description));
    }

    [Fact]
    public void Tool_names_are_snake_case()
    {
        RegisteredTools()
            .ShouldAllBe(tool => System.Text.RegularExpressions.Regex.IsMatch(tool.Name, "^[a-z]+(_[a-z]+)*$"));
    }

    [Fact]
    public void List_entities_is_read_only_not_destructive_and_idempotent()
    {
        ToolAnnotations annotations = RegisteredTools().Single(tool => tool.Name == "list_entities").Annotations!;

        annotations.ReadOnlyHint.ShouldBe(true);
        annotations.DestructiveHint.ShouldBe(false);
        annotations.IdempotentHint.ShouldBe(true);
    }

    [Theory]
    [InlineData("send_message", false, false, false)]
    [InlineData("purge", false, true, true)]
    [InlineData("resend_dead_letter", false, false, false)]
    [InlineData("dead_letter_message", false, false, false)]
    public void Write_tool_hints_follow_the_spec(string name, bool readOnly, bool destructive, bool idempotent)
    {
        ToolAnnotations annotations = RegisteredTools().Single(tool => tool.Name == name).Annotations!;

        annotations.ReadOnlyHint.ShouldBe(readOnly);
        annotations.DestructiveHint.ShouldBe(destructive);
        annotations.IdempotentHint.ShouldBe(idempotent);
        annotations.OpenWorldHint.ShouldBe(false);
    }

    private static IReadOnlyList<Tool> RegisteredTools()
    {
        ServiceCollection services = new();
        services.AddLogging();
        services.AddExplorerMcp();
        using ServiceProvider provider = services.BuildServiceProvider();
        return [.. provider.GetServices<McpServerTool>().Select(tool => tool.ProtocolTool)];
    }
}
