using System.Globalization;
using Azure.Messaging.ServiceBus;
using ServiceBusEmulatorExplorer.Models;

namespace ServiceBusEmulatorExplorer.Services;

/// <summary>
/// Peeks messages with a receiver created per operation; peeking never locks, completes or moves a message.
/// </summary>
public sealed class MessageService(ServiceBusClient client, ILogger<MessageService> logger) : IMessageService
{
    private const int PeekBatchSize = 100;

    public async Task<MessageCounts> CountAsync(EntityAddress entity, CancellationToken cancellationToken)
    {
        long active = 0;
        long scheduled = 0;
        bool mainCapped;
        await using (ServiceBusReceiver receiver = CreateReceiver(entity, SubQueue.None))
        {
            mainCapped = await PeekUpToLimitAsync(
                receiver,
                message =>
                {
                    if (message.State == ServiceBusMessageState.Scheduled)
                    {
                        scheduled++;
                    }
                    else
                    {
                        active++;
                    }
                },
                cancellationToken);
        }

        long deadLetter = 0;
        bool deadLetterCapped;
        await using (ServiceBusReceiver receiver = CreateReceiver(entity, SubQueue.DeadLetter))
        {
            deadLetterCapped = await PeekUpToLimitAsync(receiver, _ => deadLetter++, cancellationToken);
        }

        logger.LogDebug(
            "Counted {Entity}: {Active} active, {Scheduled} scheduled, {DeadLetter} dead-letter",
            entity,
            active,
            scheduled,
            deadLetter);
        return new MessageCounts(
            new MessageCount(active, mainCapped),
            new MessageCount(scheduled, mainCapped),
            new MessageCount(deadLetter, deadLetterCapped));
    }

    public async Task<IReadOnlyList<MessageSummary>> PeekAsync(
        EntityAddress entity,
        SubQueueKind subQueue,
        long? fromSequenceNumber,
        int count,
        CancellationToken cancellationToken)
    {
        List<MessageSummary> messages = [];
        await using ServiceBusReceiver receiver = CreateReceiver(entity, ToSubQueue(subQueue));
        long? from = fromSequenceNumber;
        while (messages.Count < count)
        {
            IReadOnlyList<ServiceBusReceivedMessage> batch =
                await receiver.PeekMessagesAsync(count - messages.Count, from, cancellationToken);
            if (batch.Count == 0)
            {
                break;
            }

            messages.AddRange(batch.Select(ToSummary));
            from = batch[^1].SequenceNumber + 1;
        }

        logger.LogDebug("Peeked {MessageCount} messages from {Entity} {SubQueue}", messages.Count, entity, subQueue);
        return messages;
    }

    public async Task<MessageDetail?> GetDetailAsync(
        EntityAddress entity,
        SubQueueKind subQueue,
        long sequenceNumber,
        CancellationToken cancellationToken)
    {
        await using ServiceBusReceiver receiver = CreateReceiver(entity, ToSubQueue(subQueue));
        ServiceBusReceivedMessage? message = await receiver.PeekMessageAsync(sequenceNumber, cancellationToken);
        return message is not null && message.SequenceNumber == sequenceNumber ? ToDetail(message) : null;
    }

    private static MessageDetail ToDetail(ServiceBusReceivedMessage message)
    {
        return new MessageDetail
        {
            SequenceNumber = message.SequenceNumber,
            MessageId = message.MessageId,
            State = message.State.ToString(),
            DeliveryCount = message.DeliveryCount,
            EnqueuedTime = message.EnqueuedTime,
            ScheduledEnqueueTime = message.ScheduledEnqueueTime,
            ExpiresAt = message.ExpiresAt,
            TimeToLive = message.TimeToLive,
            ContentType = message.ContentType,
            CorrelationId = message.CorrelationId,
            SessionId = message.SessionId,
            PartitionKey = message.PartitionKey,
            ReplyTo = message.ReplyTo,
            To = message.To,
            Subject = message.Subject,
            Body = message.Body,
            ApplicationProperties = message.ApplicationProperties.ToDictionary(
                property => property.Key,
                property => Convert.ToString(property.Value, CultureInfo.InvariantCulture) ?? ""),
            DeadLetterReason = message.DeadLetterReason,
            DeadLetterErrorDescription = message.DeadLetterErrorDescription,
            DeadLetterSource = message.DeadLetterSource
        };
    }

    private static MessageSummary ToSummary(ServiceBusReceivedMessage message)
    {
        return new MessageSummary(
            message.SequenceNumber,
            message.MessageId,
            message.EnqueuedTime,
            message.DeliveryCount,
            message.State.ToString(),
            message.Body.ToMemory().Length,
            message.Subject);
    }

    private static SubQueue ToSubQueue(SubQueueKind subQueue)
    {
        return subQueue == SubQueueKind.DeadLetter ? SubQueue.DeadLetter : SubQueue.None;
    }

    /// <summary>
    /// Peeks up to the count limit; returns true when more messages remain beyond it.
    /// </summary>
    private static async Task<bool> PeekUpToLimitAsync(
        ServiceBusReceiver receiver,
        Action<ServiceBusReceivedMessage> onMessage,
        CancellationToken cancellationToken)
    {
        int seen = 0;
        long? fromSequenceNumber = null;
        while (seen < MessageCounts.Limit)
        {
            int batchSize = Math.Min(PeekBatchSize, MessageCounts.Limit - seen);
            IReadOnlyList<ServiceBusReceivedMessage> batch =
                await receiver.PeekMessagesAsync(batchSize, fromSequenceNumber, cancellationToken);
            if (batch.Count == 0)
            {
                return false;
            }

            foreach (ServiceBusReceivedMessage message in batch)
            {
                onMessage(message);
            }

            seen += batch.Count;
            fromSequenceNumber = batch[^1].SequenceNumber + 1;
        }

        ServiceBusReceivedMessage? next = await receiver.PeekMessageAsync(fromSequenceNumber, cancellationToken);
        return next is not null;
    }

    private ServiceBusReceiver CreateReceiver(EntityAddress entity, SubQueue subQueue)
    {
        ServiceBusReceiverOptions options = new() { SubQueue = subQueue };
        return entity.Subscription is { } subscription
            ? client.CreateReceiver(entity.QueueOrTopic, subscription, options)
            : client.CreateReceiver(entity.QueueOrTopic, options);
    }
}
