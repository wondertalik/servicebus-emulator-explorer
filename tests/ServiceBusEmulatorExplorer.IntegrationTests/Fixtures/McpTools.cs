namespace ServiceBusEmulatorExplorer.IntegrationTests.Fixtures;

/// <summary>
/// Tool names the tests expect the server to list.
/// </summary>
public static class McpTools
{
    public static readonly string[] ReadToolNames = ["list_entities", "peek_messages"];
}
