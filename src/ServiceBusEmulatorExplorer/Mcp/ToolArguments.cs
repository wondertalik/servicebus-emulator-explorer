using System.Globalization;
using System.Text.Json;
using ServiceBusEmulatorExplorer.Models;

namespace ServiceBusEmulatorExplorer.Mcp;

/// <summary>
/// An argument the agent got wrong. The message names the argument and how to fix it; it never quotes message
/// content.
/// </summary>
public sealed class ToolArgumentException(string argument, string message) : Exception(message)
{
    public string Argument { get; } = argument;
}

/// <summary>
/// Argument validation shared by the tools. The SDK reports a missing or wrongly typed argument only as a generic
/// failure, so every tool checks its own and names the offending one.
/// </summary>
public static class ToolArguments
{
    /// <summary>
    /// The entity, given as <c>queue</c>, or as <c>topic</c> together with <c>subscription</c>; exactly one form.
    /// </summary>
    public static EntityAddress Entity(string? queue, string? topic, string? subscription)
    {
        string? queueName = Name(nameof(queue), queue);
        string? topicName = Name(nameof(topic), topic);
        string? subscriptionName = Name(nameof(subscription), subscription);
        if (queueName is not null && (topicName is not null || subscriptionName is not null))
        {
            throw new ToolArgumentException(nameof(queue),
                "Give either queue, or topic together with subscription, not both.");
        }

        if (queueName is not null)
        {
            return EntityAddress.ForQueue(queueName);
        }

        if (topicName is not null && subscriptionName is not null)
        {
            return EntityAddress.ForSubscription(topicName, subscriptionName);
        }

        if (topicName is not null)
        {
            throw new ToolArgumentException(nameof(subscription),
                "subscription is required together with topic: messages live in a topic's subscriptions. list_entities shows them.");
        }

        if (subscriptionName is not null)
        {
            throw new ToolArgumentException(nameof(topic), "topic is required together with subscription.");
        }

        throw new ToolArgumentException(nameof(queue),
            "Give the entity: queue, or topic together with subscription. list_entities shows the names.");
    }

    /// <summary>
    /// Where a message is sent: <c>queue</c> or <c>topic</c>, exactly one.
    /// </summary>
    public static SendTarget Target(string? queue, string? topic)
    {
        string? queueName = Name(nameof(queue), queue);
        string? topicName = Name(nameof(topic), topic);
        return (queueName, topicName) switch
        {
            ({ } name, null) => SendTarget.Queue(name),
            (null, { } name) => SendTarget.Topic(name),
            (null, null) => throw new ToolArgumentException(nameof(queue),
                "Give queue or topic to send to. list_entities shows the names."),
            _ => throw new ToolArgumentException(nameof(queue), "Give either queue or topic, not both.")
        };
    }

    /// <summary>
    /// A value the tool cannot work without. The value itself never appears in the message.
    /// </summary>
    public static string Required(string argument, string? value, string hint)
    {
        return value ?? throw new ToolArgumentException(argument, $"{argument} is required: {hint}");
    }

    /// <summary>
    /// An optional UTC time in ISO 8601, such as <c>2026-12-02T10:30:00Z</c>.
    /// </summary>
    public static DateTimeOffset? UtcTime(string argument, string? value)
    {
        if (value is null)
        {
            return null;
        }

        return DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out DateTimeOffset time)
            ? time
            : throw new ToolArgumentException(argument,
                $"{argument} must be a UTC time in ISO 8601, for example 2026-12-02T10:30:00Z.");
    }

    /// <summary>
    /// Application properties: string values, or numbers and booleans, which are sent as their text.
    /// </summary>
    public static IReadOnlyDictionary<string, string> Properties(string argument,
        IReadOnlyDictionary<string, JsonElement>? properties)
    {
        Dictionary<string, string> result = [];
        foreach ((string key, JsonElement value) in properties ?? new Dictionary<string, JsonElement>())
        {
            if (string.IsNullOrWhiteSpace(key))
            {
                throw new ToolArgumentException(argument, $"{argument} names must not be empty.");
            }

            result[key] = value.ValueKind switch
            {
                JsonValueKind.String => value.GetString()!,
                JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False => value.GetRawText(),
                // The key is named; the value is not repeated.
                _ => throw new ToolArgumentException(argument,
                    $"{argument} value of \"{key}\" must be a string, number or boolean.")
            };
        }

        return result;
    }

    /// <summary>
    /// How a tool result names an entity: <c>queue orders</c>, <c>topic events subscription all</c>.
    /// </summary>
    public static string Describe(EntityAddress entity)
    {
        return entity.Subscription is { } subscription
            ? $"topic {entity.QueueOrTopic} subscription {subscription}"
            : $"queue {entity.QueueOrTopic}";
    }

    /// <summary>
    /// <c>active</c> (the default) or <c>dead-letter</c>.
    /// </summary>
    public static SubQueueKind SubQueue(string? subQueue)
    {
        return subQueue?.Trim().ToLowerInvariant() switch
        {
            null or "active" => SubQueueKind.Main,
            "dead-letter" => SubQueueKind.DeadLetter,
            _ => throw new ToolArgumentException(nameof(subQueue), "subQueue must be active or dead-letter.")
        };
    }

    /// <summary>
    /// The name a tool result uses for a sub-queue.
    /// </summary>
    public static string SubQueueName(SubQueueKind subQueue)
    {
        return subQueue == SubQueueKind.DeadLetter ? "dead-letter" : "active";
    }

    /// <summary>
    /// An optional whole number in a range, with its default.
    /// </summary>
    public static int Range(string argument, int? value, int min, int max, int fallback)
    {
        int actual = value ?? fallback;
        return actual >= min && actual <= max
            ? actual
            : throw new ToolArgumentException(argument, $"{argument} must be between {min} and {max}.");
    }

    /// <summary>
    /// An optional sequence number to start from.
    /// </summary>
    public static long? SequenceNumber(string argument, long? value)
    {
        return value is < 0
            ? throw new ToolArgumentException(argument, $"{argument} must not be negative.")
            : value;
    }

    /// <summary>
    /// Null when the argument was not given; an empty or blank value is an error rather than "not given".
    /// </summary>
    private static string? Name(string argument, string? value)
    {
        if (value is null)
        {
            return null;
        }

        return string.IsNullOrWhiteSpace(value)
            ? throw new ToolArgumentException(argument, $"{argument} must not be empty.")
            : value.Trim();
    }
}
