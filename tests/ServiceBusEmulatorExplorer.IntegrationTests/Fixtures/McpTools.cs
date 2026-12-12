namespace ServiceBusEmulatorExplorer.IntegrationTests.Fixtures;

/// <summary>
/// Tool names the tests expect the server to list.
/// </summary>
public static class McpTools
{
    public static readonly string[] ReadToolNames = ["list_entities", "peek_messages"];

    public static readonly string[] WriteToolNames =
        ["send_message", "purge", "resend_dead_letter", "dead_letter_message"];

    public static string[] AllToolNames => [.. ReadToolNames, .. WriteToolNames];
}
