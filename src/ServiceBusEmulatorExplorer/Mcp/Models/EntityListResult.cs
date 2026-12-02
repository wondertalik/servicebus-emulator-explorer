using ServiceBusEmulatorExplorer.Models;

namespace ServiceBusEmulatorExplorer.Mcp.Models;

/// <summary>
/// Result of <c>list_entities</c>: queues, and topics with their subscriptions.
/// </summary>
public sealed record EntityListResult(IReadOnlyList<QueueEntry> Queues, IReadOnlyList<TopicEntry> Topics);

public sealed record QueueEntry(string Name, string Status, bool RequiresSession, EntityCounts? Counts);

public sealed record TopicEntry(string Name, string Status, IReadOnlyList<SubscriptionEntry> Subscriptions);

public sealed record SubscriptionEntry(string Name, string Status, bool RequiresSession, EntityCounts? Counts);

/// <summary>
/// Peek-based counts; null when <c>includeCounts</c> was false.
/// </summary>
public sealed record EntityCounts(CountValue Active, CountValue Scheduled, CountValue DeadLetter)
{
    public static EntityCounts From(MessageCounts counts)
    {
        return new EntityCounts(CountValue.From(counts.Active), CountValue.From(counts.Scheduled),
            CountValue.From(counts.DeadLetter));
    }
}

/// <summary>
/// A count; <see cref="AtLeast"/> is true when counting stopped at the cap, so the real number is higher.
/// </summary>
public sealed record CountValue(long Count, bool AtLeast)
{
    public static CountValue From(MessageCount count)
    {
        return new CountValue(count.Value, count.Capped);
    }
}
