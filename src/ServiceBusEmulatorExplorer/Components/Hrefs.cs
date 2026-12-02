namespace ServiceBusEmulatorExplorer.Components;

/// <summary>
/// The app's URLs, relative to the base path; entity names are escaped as one path segment each.
/// </summary>
public static class Hrefs
{
    public const string Home = "";

    public const string Queues = "queues";

    public const string Topics = "topics";

    public static string Queue(string queue)
    {
        return $"queues/{Uri.EscapeDataString(queue)}";
    }

    public static string Topic(string topic)
    {
        return $"topics/{Uri.EscapeDataString(topic)}";
    }

    public static string Subscription(string topic, string subscription)
    {
        return $"topics/{Uri.EscapeDataString(topic)}/subscriptions/{Uri.EscapeDataString(subscription)}";
    }
}
