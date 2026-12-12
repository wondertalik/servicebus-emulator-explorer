using System.ComponentModel;
using ModelContextProtocol.Server;
using ServiceBusEmulatorExplorer.Mcp.Models;
using ServiceBusEmulatorExplorer.Models;
using ServiceBusEmulatorExplorer.Services;

namespace ServiceBusEmulatorExplorer.Mcp;

/// <summary>
/// <c>list_entities</c>.
/// </summary>
[McpServerToolType]
public sealed class EntityTools(IEntityService entities, IMessageService messages, ILogger<EntityTools> logger)
{
    [McpServerTool(Name = "list_entities", Title = "List queues, topics and subscriptions", ReadOnly = true,
        Destructive = false, Idempotent = true, OpenWorld = false, UseStructuredContent = true)]
    [Description(
        "Lists the queues, and the topics with their subscriptions, of the local Service Bus emulator, with status " +
        "and whether each requires sessions. Unless includeCounts is false, every queue and subscription has " +
        "active, scheduled and deadLetter counts, found by peeking one entity at a time. Counts are lower bounds: " +
        "atLeast is true when counting stopped at 1000. Read-only: changes nothing. This server works on the " +
        "local emulator only. In read-only mode the write tools (resend_dead_letter, dead_letter_message, send_message, purge) are absent.")]
    public async Task<EntityListResult> ListEntitiesAsync(
        [Description("Count the messages of every queue and subscription. Default true; false is faster and " +
                     "returns names and status only.")]
        bool includeCounts = true,
        CancellationToken cancellationToken = default)
    {
        List<QueueEntry> queues = [];
        foreach (QueueSummary queue in await entities.GetQueuesAsync(cancellationToken))
        {
            EntityCounts? counts = includeCounts
                ? await CountAsync(EntityAddress.ForQueue(queue.Name), cancellationToken)
                : null;
            queues.Add(new QueueEntry(queue.Name, queue.Status, queue.RequiresSession, counts));
        }

        List<TopicEntry> topics = [];
        foreach (TopicSummary topic in await entities.GetTopicsAsync(cancellationToken))
        {
            List<SubscriptionEntry> subscriptions = [];
            foreach (SubscriptionSummary subscription in
                     await entities.GetSubscriptionsAsync(topic.Name, cancellationToken) ?? [])
            {
                EntityCounts? counts = includeCounts
                    ? await CountAsync(EntityAddress.ForSubscription(topic.Name, subscription.Name), cancellationToken)
                    : null;
                subscriptions.Add(new SubscriptionEntry(subscription.Name, subscription.Status,
                    subscription.RequiresSession, counts));
            }

            topics.Add(new TopicEntry(topic.Name, topic.Status, subscriptions));
        }

        logger.LogInformation("Tool list_entities: {Queues} queues, {Topics} topics, counts {IncludeCounts}",
            queues.Count, topics.Count, includeCounts);
        return new EntityListResult(queues, topics);
    }

    private async Task<EntityCounts> CountAsync(EntityAddress entity, CancellationToken cancellationToken)
    {
        return EntityCounts.From(await messages.CountAsync(entity, cancellationToken));
    }
}
