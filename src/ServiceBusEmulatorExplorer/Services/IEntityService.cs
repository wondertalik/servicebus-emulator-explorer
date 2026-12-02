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
    /// A queue's or subscription's settings, from one admin call.
    /// </summary>
    Task<EntityProperties> GetPropertiesAsync(EntityAddress entity, CancellationToken cancellationToken);

    /// <summary>
    /// A topic's settings, from one admin call; null when the topic does not exist.
    /// </summary>
    Task<EntityProperties?> GetTopicPropertiesAsync(string topic, CancellationToken cancellationToken);

    /// <summary>
    /// Whether the entity a re-send from this queue or subscription sends to has duplicate detection: the queue
    /// itself, or the subscription's topic. Throws when the setting cannot be read.
    /// </summary>
    Task<bool> GetResendTargetRequiresDuplicateDetectionAsync(EntityAddress entity,
        CancellationToken cancellationToken);

    /// <summary>
    /// Whether a queue or subscription only allows session-aware receives.
    /// </summary>
    Task<bool> GetRequiresSessionAsync(EntityAddress entity, CancellationToken cancellationToken);
}
