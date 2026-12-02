namespace ServiceBusEmulatorExplorer.Models;

/// <summary>
/// A queue, or a subscription of a topic: anything messages can be peeked from.
/// </summary>
public sealed record EntityAddress
{
    private EntityAddress(string queueOrTopic, string? subscription)
    {
        QueueOrTopic = queueOrTopic;
        Subscription = subscription;
    }

    /// <summary>
    /// Queue name, or the topic name of a subscription.
    /// </summary>
    public string QueueOrTopic { get; }

    /// <summary>
    /// Subscription name; null for a queue.
    /// </summary>
    public string? Subscription { get; }

    public bool IsSubscription => Subscription is not null;

    public static EntityAddress ForQueue(string queue)
    {
        return new EntityAddress(queue, null);
    }

    public static EntityAddress ForSubscription(string topic, string subscription)
    {
        return new EntityAddress(topic, subscription);
    }

    public override string ToString()
    {
        return IsSubscription ? $"{QueueOrTopic}/subscriptions/{Subscription}" : QueueOrTopic;
    }
}
