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
