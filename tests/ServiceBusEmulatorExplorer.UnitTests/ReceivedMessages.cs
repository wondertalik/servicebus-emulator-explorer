using NSubstitute;
using ServiceBusEmulatorExplorer.Models;
using ServiceBusEmulatorExplorer.Services;

namespace ServiceBusEmulatorExplorer.UnitTests;

/// <summary>
/// Received messages and a substituted handle for the Receive mode component tests.
/// </summary>
internal static class ReceivedMessages
{
    public static readonly DateTimeOffset LockedUntil = new(2026, 12, 1, 10, 1, 0, TimeSpan.Zero);

    public static ReceivedMessage Received(long sequenceNumber, ReceivedStatus status = ReceivedStatus.Locked,
        string? error = null)
    {
        DateTimeOffset enqueued = new(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);
        MessageDetail detail = new()
        {
            SequenceNumber = sequenceNumber,
            MessageId = $"message-{sequenceNumber}",
            State = "Active",
            DeliveryCount = 1,
            EnqueuedTime = enqueued,
            ScheduledEnqueueTime = default,
            ExpiresAt = enqueued.AddHours(1),
            TimeToLive = TimeSpan.FromHours(1),
            ContentType = "application/json",
            CorrelationId = null,
            SessionId = null,
            PartitionKey = null,
            ReplyTo = null,
            To = null,
            Subject = "order-created",
            Body = BinaryData.FromString($$"""{"id":{{sequenceNumber}}}"""),
            ApplicationProperties = new Dictionary<string, string>(),
            DeadLetterReason = null,
            DeadLetterErrorDescription = null,
            DeadLetterSource = null
        };
        return new ReceivedMessage(detail, status, status == ReceivedStatus.Removed ? null : LockedUntil, error);
    }

    /// <summary>
    /// A handle whose messages are whatever <paramref name="rows"/> returns when asked.
    /// </summary>
    public static IReceivedBatch Batch(Func<IReadOnlyList<ReceivedMessage>> rows)
    {
        IReceivedBatch batch = Substitute.For<IReceivedBatch>();
        batch.Messages.Returns(_ => rows());
        return batch;
    }
}
