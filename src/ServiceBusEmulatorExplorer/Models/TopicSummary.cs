namespace ServiceBusEmulatorExplorer.Models;

/// <summary>
/// A topic; the subscription count is computed by listing subscriptions, because the emulator reports 0.
/// </summary>
public sealed record TopicSummary(string Name, string Status, long MaxSizeInMegabytes, int SubscriptionCount);
