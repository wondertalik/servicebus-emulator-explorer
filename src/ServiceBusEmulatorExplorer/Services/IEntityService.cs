using ServiceBusEmulatorExplorer.Models;

namespace ServiceBusEmulatorExplorer.Services;

/// <summary>
/// Reads entities from the emulator admin API. Never reports message counts: the emulator returns 0 for them.
/// </summary>
public interface IEntityService
{
    Task<IReadOnlyList<QueueSummary>> GetQueuesAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<TopicSummary>> GetTopicsAsync(CancellationToken cancellationToken);

    /// <summary>
    /// The topic's subscriptions with their rules, or null when the topic does not exist.
    /// </summary>
    Task<IReadOnlyList<SubscriptionSummary>?> GetSubscriptionsAsync(string topic, CancellationToken cancellationToken);
}
