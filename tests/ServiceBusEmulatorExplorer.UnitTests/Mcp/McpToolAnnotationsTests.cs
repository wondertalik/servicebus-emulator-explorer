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

    private static IReadOnlyList<Tool> RegisteredTools()
    {
        ServiceCollection services = new();
        services.AddLogging();
        services.AddExplorerMcp();
        using ServiceProvider provider = services.BuildServiceProvider();
        return [.. provider.GetServices<McpServerTool>().Select(tool => tool.ProtocolTool)];
    }
}
