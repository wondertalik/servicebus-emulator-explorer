using ServiceBusEmulatorExplorer.Models;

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

    /// <summary>
    /// The explorer of a queue or subscription, on its Messages tab or its Dead-letter tab.
    /// </summary>
    public static string Explorer(EntityAddress entity, bool deadLetter = false)
    {
        string href = entity.Subscription is { } subscription
            ? Subscription(entity.QueueOrTopic, subscription)
            : Queue(entity.QueueOrTopic);
        return deadLetter ? $"{href}/{DeadLetterSegment}" : href;
    }

    /// <summary>
    /// Whether a base-relative path is an explorer URL of a Dead-letter tab. Names are escaped single segments, so
    /// the number of segments tells the tab suffix from an entity called dead-letter.
    /// </summary>
    public static bool IsDeadLetterTab(string relativePath)
    {
        int end = relativePath.IndexOfAny(['?', '#']);
        string[] segments = (end < 0 ? relativePath : relativePath[..end]).Split('/');
        return segments[^1] == DeadLetterSegment && segments switch
        {
            ["queues", _, _] => true,
            ["topics", _, "subscriptions", _, _] => true,
            _ => false
        };
    }

    /// <summary>
    /// The tab a base-relative path names on this entity's explorer: true for Dead-letter, false for Messages,
    /// null when the path is not one of the entity's two explorer URLs.
    /// </summary>
    public static bool? TabOf(string relativePath, EntityAddress entity)
    {
        int end = relativePath.IndexOfAny(['?', '#']);
        string[] segments = (end < 0 ? relativePath : relativePath[..end]).Split('/')
            .Select(Uri.UnescapeDataString)
            .ToArray();
        string[] own = entity.Subscription is { } subscription
            ? ["topics", entity.QueueOrTopic, "subscriptions", subscription]
            : ["queues", entity.QueueOrTopic];
        if (!segments.AsSpan().StartsWith(own))
        {
            return null;
        }

        return segments.Length == own.Length
            ? false
            : segments.Length == own.Length + 1 && segments[^1] == DeadLetterSegment
                ? true
                : null;
    }

    private const string DeadLetterSegment = "dead-letter";
}
