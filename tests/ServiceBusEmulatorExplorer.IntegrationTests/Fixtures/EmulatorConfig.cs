using System.Text.Json;

namespace ServiceBusEmulatorExplorer.IntegrationTests.Fixtures;

/// <summary>
/// Entity names from the emulator config file the fixture starts with.
/// </summary>
public static class EmulatorConfig
{
    private static readonly Lazy<JsonElement> Namespace = new(() =>
    {
        using JsonDocument document =
            JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "emulator-config.json")));
        return document.RootElement.GetProperty("UserConfig").GetProperty("Namespaces")[0].Clone();
    });

    public static IReadOnlyList<string> QueueNames => Names("Queues");

    public static IReadOnlyList<string> TopicNames => Names("Topics");

    public static IReadOnlyList<string> SubscriptionNames(string topic)
    {
        return Namespace.Value.GetProperty("Topics").EnumerateArray()
            .Single(item => item.GetProperty("Name").GetString() == topic)
            .GetProperty("Subscriptions").EnumerateArray()
            .Select(item => item.GetProperty("Name").GetString()!)
            .ToArray();
    }

    private static string[] Names(string kind)
    {
        return Namespace.Value.GetProperty(kind).EnumerateArray()
            .Select(item => item.GetProperty("Name").GetString()!)
            .ToArray();
    }
}
