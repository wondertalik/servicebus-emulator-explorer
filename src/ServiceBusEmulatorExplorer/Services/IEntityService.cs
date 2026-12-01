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

    /// <summary>
    /// Name of the emulator's namespace.
    /// </summary>
    Task<string> GetNamespaceNameAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Default time to live of a queue or subscription: what applies to a message without its own.
    /// </summary>
    Task<TimeSpan> GetDefaultTimeToLiveAsync(EntityAddress entity, CancellationToken cancellationToken);

    /// <summary>
    /// Whether a queue or subscription only allows session-aware receives.
    /// </summary>
    Task<bool> GetRequiresSessionAsync(EntityAddress entity, CancellationToken cancellationToken);
}
