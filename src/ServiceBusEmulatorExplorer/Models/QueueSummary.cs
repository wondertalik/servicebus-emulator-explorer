namespace ServiceBusEmulatorExplorer.Models;

/// <summary>
/// A queue as the admin API describes it; message counts come from <see cref="MessageCounts" />.
/// </summary>
public sealed record QueueSummary(string Name, string Status, long MaxSizeInMegabytes, bool RequiresSession);
