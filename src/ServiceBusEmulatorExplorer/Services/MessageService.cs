using System.Globalization;
using Azure.Messaging.ServiceBus;
using ServiceBusEmulatorExplorer.Models;

namespace ServiceBusEmulatorExplorer.Services;

/// <summary>
/// Peeks messages with a receiver created per operation; peeking never locks, completes or moves a message.
/// </summary>
public sealed class MessageService(
    ServiceBusClient client,
    WriteGuard guard,
    IEntityService entities,
    ILogger<MessageService> logger)
    : IMessageService
{
    private const int PeekBatchSize = 100;

    private const int ReceiveBatchSize = 100;

    /// <summary>
    /// How long a receive waits for more messages before the sub-queue counts as empty.
    /// </summary>
    private static readonly TimeSpan ReceiveWait = TimeSpan.FromSeconds(2);

    /// <summary>
    /// The emulator can return an empty receive while messages remain (it lags after heavy work). A purge or
    /// re-send keeps going while a peek still finds them, and gives up after this long without progress.
    /// </summary>
    private static readonly TimeSpan StallLimit = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Bound for one send or completion inside a re-send, which does not follow the caller's cancellation.
    /// </summary>
    private static readonly TimeSpan MessageStepTimeout = TimeSpan.FromSeconds(30);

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
        return
        [
            .. (await PeekRawAsync(entity, subQueue, fromSequenceNumber, count, cancellationToken)).Select(ToSummary)
        ];
    }

    public async Task<IReadOnlyList<MessageDetail>> PeekDetailsAsync(
        EntityAddress entity,
        SubQueueKind subQueue,
        long? fromSequenceNumber,
        int count,
        CancellationToken cancellationToken)
    {
        return
        [
            .. (await PeekRawAsync(entity, subQueue, fromSequenceNumber, count, cancellationToken)).Select(ToDetail)
        ];
    }

    private async Task<List<ServiceBusReceivedMessage>> PeekRawAsync(
        EntityAddress entity,
        SubQueueKind subQueue,
        long? fromSequenceNumber,
        int count,
        CancellationToken cancellationToken)
    {
        List<ServiceBusReceivedMessage> messages = [];
        await using ServiceBusReceiver receiver = CreateReceiver(entity, ToSubQueue(subQueue));
        long? from = fromSequenceNumber;
        while (messages.Count < count)
        {
            IReadOnlyList<ServiceBusReceivedMessage> batch = await receiver.PeekMessagesAsync(
                Math.Min(count - messages.Count, PeekBatchSize), from, cancellationToken);
            if (batch.Count == 0)
            {
                break;
            }

            messages.AddRange(batch);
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

    public async Task<SentMessage> SendAsync(SendTarget target, OutgoingMessage message,
        CancellationToken cancellationToken)
    {
        await guard.EnsureCanSendAsync(target, message, cancellationToken);
        ServiceBusMessage outgoing = new(message.Body)
        {
            ContentType = NullIfEmpty(message.ContentType),
            Subject = NullIfEmpty(message.Subject),
            CorrelationId = NullIfEmpty(message.CorrelationId),
            SessionId = NullIfEmpty(message.SessionId),
            // Set here when not given, so the caller learns the ID the message was sent with.
            MessageId = NullIfEmpty(message.MessageId) ?? Guid.NewGuid().ToString()
        };

        if (message.TimeToLive is { } timeToLive)
        {
            outgoing.TimeToLive = timeToLive;
        }

        foreach ((string key, string value) in message.ApplicationProperties)
        {
            outgoing.ApplicationProperties[key] = value;
        }

        await using ServiceBusSender sender = client.CreateSender(target.Name);
        // The message ID is not logged: an agent can use it later to select a dead letter.
        if (message.ScheduledEnqueueTime is { } scheduled)
        {
            long sequenceNumber = await sender.ScheduleMessageAsync(outgoing, scheduled, cancellationToken);
            logger.LogInformation("Scheduled message {SequenceNumber} on {Target} for {Scheduled}", sequenceNumber,
                target,
                scheduled);
            return new SentMessage(outgoing.MessageId, sequenceNumber);
        }

        await sender.SendMessageAsync(outgoing, cancellationToken);
        logger.LogInformation("Sent a message to {Target}", target);
        return new SentMessage(outgoing.MessageId, null);
    }

    public async Task<PurgeResult> PurgeAsync(
        EntityAddress entity,
        SubQueueKind subQueue,
        CancellationToken cancellationToken)
    {
        await guard.EnsureCanReceiveAsync(entity, cancellationToken);
        int removed = 0;
        bool cancelled = false;
        bool incomplete = false;
        await using ServiceBusReceiver receiver = CreateReceiver(entity, ToSubQueue(subQueue));
        try
        {
            DateTimeOffset lastProgress = DateTimeOffset.UtcNow;
            while (true)
            {
                IReadOnlyList<ServiceBusReceivedMessage> batch =
                    await receiver.ReceiveMessagesAsync(ReceiveBatchSize, ReceiveWait, cancellationToken);
                if (batch.Count == 0)
                {
                    if (!await AnyPeekedAsync(entity, subQueue, IsReceivable, cancellationToken))
                    {
                        break;
                    }

                    if (DateTimeOffset.UtcNow - lastProgress > StallLimit)
                    {
                        incomplete = true;
                        break;
                    }

                    continue;
                }

                foreach (ServiceBusReceivedMessage message in batch)
                {
                    await receiver.CompleteMessageAsync(message, cancellationToken);
                    removed++;
                }

                lastProgress = DateTimeOffset.UtcNow;
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            cancelled = true;
        }

        logger.LogInformation("Purged {Removed} messages from {Entity} {SubQueue}{Outcome}", removed, entity,
            subQueue,
            cancelled ? " before it was cancelled" : incomplete ? "; the emulator stopped handing out the rest" : "");
        return new PurgeResult(removed, cancelled, incomplete);
    }

    public async Task<ResendResult> ResendDeadLettersAsync(
        EntityAddress entity,
        IReadOnlyCollection<long> sequenceNumbers,
        CancellationToken cancellationToken)
    {
        await guard.EnsureCanReceiveAsync(entity, cancellationToken);
        // With duplicate detection a copy that kept the ID would be dropped silently while its send succeeds.
        bool newMessageIds = await TargetRequiresDuplicateDetectionAsync(entity, cancellationToken);
        return await ResendPassAsync(entity, sequenceNumbers, newMessageIds, cancellationToken);
    }

    public async Task<ResendSelection> ResendDeadLettersAsync(
        EntityAddress entity,
        DeadLetterSelector selector,
        bool allMatches,
        CancellationToken cancellationToken)
    {
        await guard.EnsureCanReceiveAsync(entity, cancellationToken);
        bool newMessageIds = await TargetRequiresDuplicateDetectionAsync(entity, cancellationToken);

        // Matches are found by peeking, which locks nothing; only the selected messages are then received.
        List<ServiceBusReceivedMessage> deadLetters =
            await PeekRawAsync(entity, SubQueueKind.DeadLetter, null, int.MaxValue, cancellationToken);
        List<ServiceBusReceivedMessage> matches = [.. deadLetters.Where(selector.Matches)];
        IReadOnlyDictionary<long, string> messageIds =
            matches.ToDictionary(message => message.SequenceNumber, message => message.MessageId);
        long[] sequenceNumbers = [.. matches.Select(message => message.SequenceNumber)];
        if (matches.Count == 0 || (matches.Count > 1 && !allMatches))
        {
            logger.LogInformation(
                "Re-send by {Selector} on {Entity}: {Matches} of {Scanned} dead letters match; nothing re-sent",
                selector.Kind, entity, matches.Count, deadLetters.Count);
            return new ResendSelection(new ResendResult([]), deadLetters.Count, sequenceNumbers, messageIds);
        }

        ResendResult result = await ResendPassAsync(entity, sequenceNumbers, newMessageIds, cancellationToken);
        return new ResendSelection(result, deadLetters.Count, sequenceNumbers, messageIds);
    }

    /// <summary>
    /// One pass over the dead-letter queue that re-sends the given sequence numbers; the UI and the tools share it.
    /// </summary>
    private async Task<ResendResult> ResendPassAsync(
        EntityAddress entity,
        IReadOnlyCollection<long> sequenceNumbers,
        bool newMessageIds,
        CancellationToken cancellationToken)
    {
        Dictionary<long, ResendOutcome> outcomes = [];
        HashSet<long> wanted = [.. sequenceNumbers];
        List<ServiceBusReceivedMessage> toRelease = [];
        HashSet<long> seen = [];
        bool cancelled = false;

        await using ServiceBusReceiver receiver = CreateReceiver(entity, SubQueue.DeadLetter);
        await using ServiceBusSender sender = client.CreateSender(entity.QueueOrTopic);
        try
        {
            // One pass over the dead-letter queue: it ends when every selected message is handled, the queue is
            // read to the end, or a message comes round again (its lock expired while the pass was running).
            bool wrapped = false;
            DateTimeOffset lastProgress = DateTimeOffset.UtcNow;
            while (wanted.Count > 0 && !wrapped && !cancelled)
            {
                IReadOnlyList<ServiceBusReceivedMessage> batch =
                    await receiver.ReceiveMessagesAsync(ReceiveBatchSize, ReceiveWait, cancellationToken);
                if (batch.Count == 0)
                {
                    // Empty can mean the emulator lags: go on while a selected message is still there to receive.
                    bool selectedRemain = await AnyPeekedAsync(entity, SubQueueKind.DeadLetter,
                        message => wanted.Contains(message.SequenceNumber), cancellationToken);
                    if (!selectedRemain || DateTimeOffset.UtcNow - lastProgress > StallLimit)
                    {
                        break;
                    }

                    continue;
                }

                lastProgress = DateTimeOffset.UtcNow;
                foreach (ServiceBusReceivedMessage message in batch)
                {
                    // Cancellation is honoured between messages; a message already started is finished.
                    cancelled |= cancellationToken.IsCancellationRequested;
                    if (!seen.Add(message.SequenceNumber))
                    {
                        wrapped = true;
                        toRelease.Add(message);
                    }
                    else if (!cancelled && wanted.Remove(message.SequenceNumber))
                    {
                        outcomes[message.SequenceNumber] =
                            await ResendOneAsync(receiver, sender, message, newMessageIds);
                    }
                    else
                    {
                        toRelease.Add(message);
                    }
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            cancelled = true;
        }
        finally
        {
            // Held until the pass ends so they are not received twice; abandoning raises their delivery count by one.
            foreach (ServiceBusReceivedMessage message in toRelease)
            {
                await AbandonQuietlyAsync(receiver, message);
            }
        }

        ResendStatus missing = cancelled ? ResendStatus.NotProcessed : ResendStatus.NotFound;
        ResendResult result = new(
            sequenceNumbers
                .Distinct()
                .Select(sequence => outcomes.GetValueOrDefault(sequence) ?? new ResendOutcome(sequence, missing))
                .ToList(),
            cancelled);
        logger.LogInformation(
            "Re-sent {Resent} of {Selected} dead-lettered messages from {Entity}; {Released} released{Cancelled}",
            result.Resent,
            result.Outcomes.Count,
            entity,
            toRelease.Count,
            cancelled ? "; cancelled before the rest" : "");
        return result;
    }

    /// <summary>
    /// Reads the re-send target's duplicate detection once per re-send. Refuses when it cannot be read: guessing
    /// wrong would remove dead letters whose copies the broker dropped.
    /// </summary>
    private async Task<bool> TargetRequiresDuplicateDetectionAsync(EntityAddress entity,
        CancellationToken cancellationToken)
    {
        string target = entity.IsSubscription ? $"topic {entity.QueueOrTopic}" : $"queue {entity.QueueOrTopic}";
        try
        {
            return await entities.GetResendTargetRequiresDuplicateDetectionAsync(entity, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException
                                          || !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(exception, "Reading duplicate detection of {Target} failed; re-send refused", target);
            throw new WriteRefusedException(
                WriteRefusal.DuplicateDetectionUnknown,
                $"Re-send not started: the explorer could not read whether {target} has duplicate detection " +
                $"({exception.Message}). With duplicate detection, a copy that keeps its message ID is dropped " +
                "silently, so the explorer does not guess. Nothing was changed.");
        }
    }

    /// <summary>
    /// Sends the copy, then completes the original. Both run on their own timeout, not the caller's token: once the
    /// copy may have gone out, leaving the page must not skip the completion and leave a duplicate.
    /// </summary>
    private async Task<ResendOutcome> ResendOneAsync(
        ServiceBusReceiver receiver,
        ServiceBusSender sender,
        ServiceBusReceivedMessage message,
        bool newMessageId)
    {
        ServiceBusMessage copy = ResendCopy.Create(message, newMessageId);
        string? sentAs = newMessageId ? copy.MessageId : null;
        try
        {
            using CancellationTokenSource sendTimeout = new(MessageStepTimeout);
            await sender.SendMessageAsync(copy, sendTimeout.Token);
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Re-sending message {SequenceNumber} failed; it stays dead-lettered",
                message.SequenceNumber);
            await AbandonQuietlyAsync(receiver, message);
            return new ResendOutcome(message.SequenceNumber, ResendStatus.Failed, exception.Message);
        }

        try
        {
            using CancellationTokenSource completeTimeout = new(MessageStepTimeout);
            await receiver.CompleteMessageAsync(message, completeTimeout.Token);
            return new ResendOutcome(message.SequenceNumber, ResendStatus.Resent, NewMessageId: sentAs);
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception,
                "Message {SequenceNumber} was re-sent but its dead-lettered original could not be removed",
                message.SequenceNumber);
            return new ResendOutcome(message.SequenceNumber, ResendStatus.ResentOriginalKept, exception.Message,
                sentAs);
        }
    }

    /// <summary>
    /// Releases a lock; if that fails the lock simply expires and the message comes back the same way.
    /// </summary>
    private async Task AbandonQuietlyAsync(ServiceBusReceiver receiver, ServiceBusReceivedMessage message)
    {
        try
        {
            await receiver.AbandonMessageAsync(message);
        }
        catch (Exception exception)
        {
            logger.LogDebug(exception, "Abandoning message {SequenceNumber} failed; its lock will expire",
                message.SequenceNumber);
        }
    }

    private static string? NullIfEmpty(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value;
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
    /// Whether a peek (with its own receiver, from the start, up to the count limit) finds a matching message.
    /// </summary>
    private async Task<bool> AnyPeekedAsync(
        EntityAddress entity,
        SubQueueKind subQueue,
        Func<ServiceBusReceivedMessage, bool> match,
        CancellationToken cancellationToken)
    {
        bool found = false;
        await using ServiceBusReceiver peeker = CreateReceiver(entity, ToSubQueue(subQueue));
        await PeekUpToLimitAsync(peeker, message => found |= match(message), cancellationToken);
        return found;
    }

    /// <summary>
    /// Scheduled and deferred messages cannot be received by a plain receive.
    /// </summary>
    private static bool IsReceivable(ServiceBusReceivedMessage message)
    {
        return message.State == ServiceBusMessageState.Active;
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
