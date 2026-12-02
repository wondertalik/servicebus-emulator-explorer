namespace ServiceBusEmulatorExplorer.Models;

/// <summary>
/// A message that was sent: its ID, and the sequence number when it was scheduled.
/// </summary>
public sealed record SentMessage(string MessageId, long? SequenceNumber);
