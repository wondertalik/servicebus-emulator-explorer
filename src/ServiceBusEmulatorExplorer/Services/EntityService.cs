using Azure.Messaging.ServiceBus;
using Azure.Messaging.ServiceBus.Administration;
using ServiceBusEmulatorExplorer.Models;

namespace ServiceBusEmulatorExplorer.Services;

/// <summary>
/// Reads entities from the emulator admin API.
/// </summary>
public sealed class EntityService(ServiceBusAdministrationClient admin, ILogger<EntityService> logger) : IEntityService
{
    public async Task<IReadOnlyList<QueueSummary>> GetQueuesAsync(CancellationToken cancellationToken)
    {
        List<QueueSummary> queues = [];
        await foreach (QueueProperties queue in admin.GetQueuesAsync(cancellationToken))
        {
            queues.Add(new QueueSummary(
                queue.Name,
                queue.Status.ToString(),
                queue.MaxSizeInMegabytes,
                queue.RequiresSession));
        }

        logger.LogDebug("Loaded {QueueCount} queues", queues.Count);
        return queues;
    }

    public async Task<IReadOnlyList<TopicSummary>> GetTopicsAsync(CancellationToken cancellationToken)
    {
        List<TopicSummary> topics = [];
        await foreach (TopicProperties topic in admin.GetTopicsAsync(cancellationToken))
        {
            int subscriptionCount = 0;
            await foreach (SubscriptionProperties _ in admin.GetSubscriptionsAsync(topic.Name, cancellationToken))
            {
                subscriptionCount++;
            }

            topics.Add(new TopicSummary(
                topic.Name,
                topic.Status.ToString(),
                topic.MaxSizeInMegabytes,
                subscriptionCount));
        }

        logger.LogDebug("Loaded {TopicCount} topics", topics.Count);
        return topics;
    }

    public async Task<IReadOnlyList<SubscriptionSummary>?> GetSubscriptionsAsync(
        string topic,
        CancellationToken cancellationToken)
    {
        if (!(await admin.TopicExistsAsync(topic, cancellationToken)).Value)
        {
            return null;
        }

        List<SubscriptionSummary> subscriptions = [];
        await foreach (SubscriptionProperties subscription in admin.GetSubscriptionsAsync(topic, cancellationToken))
        {
            List<RuleSummary> rules = [];
            await foreach (RuleProperties rule in admin.GetRulesAsync(topic, subscription.SubscriptionName,
                               cancellationToken))
            {
                rules.Add(ToSummary(rule));
            }

            subscriptions.Add(new SubscriptionSummary(
                topic,
                subscription.SubscriptionName,
                subscription.Status.ToString(),
                subscription.MaxDeliveryCount,
                subscription.RequiresSession,
                rules));
        }

        logger.LogDebug("Loaded {SubscriptionCount} subscriptions of {Topic}", subscriptions.Count, topic);
        return subscriptions;
    }

    public async Task<string> GetNamespaceNameAsync(CancellationToken cancellationToken)
    {
        NamespaceProperties properties = await admin.GetNamespacePropertiesAsync(cancellationToken);
        return properties.Name;
    }

    public async Task<EntityProperties> GetPropertiesAsync(EntityAddress entity, CancellationToken cancellationToken)
    {
        if (entity.Subscription is { } subscription)
        {
            SubscriptionProperties properties =
                await admin.GetSubscriptionAsync(entity.QueueOrTopic, subscription, cancellationToken);
            return new EntityProperties
            {
                Kind = EntityKind.Subscription,
                Status = properties.Status.ToString(),
                LockDuration = properties.LockDuration,
                MaxDeliveryCount = properties.MaxDeliveryCount,
                DefaultMessageTimeToLive = properties.DefaultMessageTimeToLive,
                DeadLetteringOnMessageExpiration = properties.DeadLetteringOnMessageExpiration,
                RequiresSession = properties.RequiresSession,
                ForwardTo = NullIfEmpty(properties.ForwardTo),
                ForwardDeadLetteredMessagesTo = NullIfEmpty(properties.ForwardDeadLetteredMessagesTo)
            };
        }

        QueueProperties queue = await admin.GetQueueAsync(entity.QueueOrTopic, cancellationToken);
        return new EntityProperties
        {
            Kind = EntityKind.Queue,
            Status = queue.Status.ToString(),
            LockDuration = queue.LockDuration,
            MaxDeliveryCount = queue.MaxDeliveryCount,
            DefaultMessageTimeToLive = queue.DefaultMessageTimeToLive,
            DeadLetteringOnMessageExpiration = queue.DeadLetteringOnMessageExpiration,
            RequiresSession = queue.RequiresSession,
            ForwardTo = NullIfEmpty(queue.ForwardTo),
            ForwardDeadLetteredMessagesTo = NullIfEmpty(queue.ForwardDeadLetteredMessagesTo),
            MaxSizeInMegabytes = queue.MaxSizeInMegabytes,
            RequiresDuplicateDetection = queue.RequiresDuplicateDetection,
            DuplicateDetectionHistoryTimeWindow = queue.DuplicateDetectionHistoryTimeWindow
        };
    }

    public async Task<EntityProperties?> GetTopicPropertiesAsync(string topic, CancellationToken cancellationToken)
    {
        TopicProperties properties;
        try
        {
            properties = await admin.GetTopicAsync(topic, cancellationToken);
        }
        catch (ServiceBusException exception) when (exception.Reason == ServiceBusFailureReason.MessagingEntityNotFound)
        {
            return null;
        }

        return new EntityProperties
        {
            Kind = EntityKind.Topic,
            Status = properties.Status.ToString(),
            DefaultMessageTimeToLive = properties.DefaultMessageTimeToLive,
            MaxSizeInMegabytes = properties.MaxSizeInMegabytes,
            RequiresDuplicateDetection = properties.RequiresDuplicateDetection,
            DuplicateDetectionHistoryTimeWindow = properties.DuplicateDetectionHistoryTimeWindow
        };
    }

    public async Task<bool> GetResendTargetRequiresDuplicateDetectionAsync(EntityAddress entity,
        CancellationToken cancellationToken)
    {
        if (entity.IsSubscription)
        {
            TopicProperties topic = await admin.GetTopicAsync(entity.QueueOrTopic, cancellationToken);
            return topic.RequiresDuplicateDetection;
        }

        QueueProperties queue = await admin.GetQueueAsync(entity.QueueOrTopic, cancellationToken);
        return queue.RequiresDuplicateDetection;
    }

    public async Task<bool> GetRequiresSessionAsync(EntityAddress entity, CancellationToken cancellationToken)
    {
        if (entity.Subscription is { } subscription)
        {
            SubscriptionProperties properties =
                await admin.GetSubscriptionAsync(entity.QueueOrTopic, subscription, cancellationToken);
            return properties.RequiresSession;
        }

        QueueProperties queue = await admin.GetQueueAsync(entity.QueueOrTopic, cancellationToken);
        return queue.RequiresSession;
    }

    private static string? NullIfEmpty(string? value)
    {
        return string.IsNullOrEmpty(value) ? null : value;
    }

    private static RuleSummary ToSummary(RuleProperties rule)
    {
        string? action = rule.Action is SqlRuleAction sqlAction ? sqlAction.SqlExpression : null;
        return rule.Filter switch
        {
            // True and False derive from SqlRuleFilter, so they come first.
            TrueRuleFilter => new RuleSummary(rule.Name, "True", "1=1", action),
            FalseRuleFilter => new RuleSummary(rule.Name, "False", "1=0", action),
            SqlRuleFilter sql => new RuleSummary(rule.Name, "Sql", sql.SqlExpression, action),
            CorrelationRuleFilter correlation => new RuleSummary(rule.Name, "Correlation", Describe(correlation),
                action),
            _ => new RuleSummary(rule.Name, rule.Filter.GetType().Name, rule.Filter.ToString() ?? "", action)
        };
    }

    private static string Describe(CorrelationRuleFilter filter)
    {
        List<string> parts = [];
        Add("CorrelationId", filter.CorrelationId);
        Add("MessageId", filter.MessageId);
        Add("To", filter.To);
        Add("ReplyTo", filter.ReplyTo);
        Add("Subject", filter.Subject);
        Add("SessionId", filter.SessionId);
        Add("ReplyToSessionId", filter.ReplyToSessionId);
        Add("ContentType", filter.ContentType);
        foreach ((string key, object value) in filter.ApplicationProperties)
        {
            Add(key, value.ToString());
        }

        return string.Join(" AND ", parts);

        void Add(string name, string? value)
        {
            if (!string.IsNullOrEmpty(value))
            {
                parts.Add($"{name} = '{value}'");
            }
        }
    }
}
