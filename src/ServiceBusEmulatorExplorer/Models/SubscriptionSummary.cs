namespace ServiceBusEmulatorExplorer.Models;

/// <summary>
/// A subscription with its rules; message counts come from <see cref="MessageCounts" />.
/// </summary>
public sealed record SubscriptionSummary(
    string TopicName,
    string Name,
    string Status,
    int MaxDeliveryCount,
    bool RequiresSession,
    IReadOnlyList<RuleSummary> Rules)
{
    public EntityAddress Address => EntityAddress.ForSubscription(TopicName, Name);
}
