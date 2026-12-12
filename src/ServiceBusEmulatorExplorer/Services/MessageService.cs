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
    /// How long a re-send that kept the message ID waits for the copy to show up on the queue.
    /// </summary>
    private static readonly TimeSpan KeptIdArrivalWait = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Bound for one send or completion inside a re-send, which does not follow the caller's cancellation.
    /// </summary>
    private static readonly TimeSpan MessageStepTimeout = TimeSpan.FromSeconds(30);

    private const string NoOutcomeText =
        "No outcome was recorded for this message. Check the queue and the dead-letter queue before re-sending it.";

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
        string? error = null;
        await using ReceiverLease lease = new(CreateReceiver(entity, ToSubQueue(subQueue)), logger);
        ServiceBusReceiver receiver = lease.Receiver;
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

                logger.LogDebug("Purge of {Entity} {SubQueue}: {Removed} removed so far", entity, subQueue, removed);
                lastProgress = DateTimeOffset.UtcNow;
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            cancelled = true;
        }
        catch (Exception exception) when (removed > 0)
        {
            // Messages are already gone: report them instead of turning the whole purge into an error.
            logger.LogWarning(exception, "Purge of {Entity} {SubQueue} stopped on an error after {Removed} messages",
                entity, subQueue, removed);
            error = exception.Message;
        }

        logger.LogInformation("Purged {Removed} messages from {Entity} {SubQueue}{Outcome}", removed, entity,
            subQueue,
            cancelled ? " before it was cancelled"
            : error is not null ? " before it stopped on an error"
            : incomplete ? "; the emulator stopped handing out the rest" : "");
        return new PurgeResult(removed, cancelled, incomplete, error);
    }

    public async Task<ResendResult> ResendDeadLettersAsync(
        EntityAddress entity,
        IReadOnlyCollection<long> sequenceNumbers,
        CancellationToken cancellationToken)
    {
        await guard.EnsureCanReceiveAsync(entity, cancellationToken);
        // With duplicate detection a copy that kept the ID would be dropped silently while its send succeeds.
        bool newMessageIds = await TargetRequiresDuplicateDetectionAsync(entity, cancellationToken);
        return await ResendPassAsync(entity, sequenceNumbers, newMessageIds, false, cancellationToken);
    }

    public async Task<ResendSelection> ResendDeadLettersAsync(
        EntityAddress entity,
        MessageSelector selector,
        bool allMatches,
        MessageIdMode mode,
        CancellationToken cancellationToken)
    {
        await guard.EnsureCanReceiveAsync(entity, cancellationToken);
        (bool newMessageIds, bool verifyKeptId) = await ResolveMessageIdsAsync(entity, mode, cancellationToken);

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
            return new ResendSelection(new ResendResult([]), deadLetters.Count, sequenceNumbers, messageIds,
                newMessageIds);
        }

        ResendResult result =
            await ResendPassAsync(entity, sequenceNumbers, newMessageIds, verifyKeptId, cancellationToken);
        return new ResendSelection(result, deadLetters.Count, sequenceNumbers, messageIds, newMessageIds);
    }

    /// <summary>
    /// Whether copies get new IDs, and whether a kept ID must be verified on the queue before the original goes.
    /// Keeping the ID on a topic with duplicate detection is refused: a copy sent to a topic cannot be peeked.
    /// </summary>
    private async Task<(bool NewMessageIds, bool VerifyKeptId)> ResolveMessageIdsAsync(EntityAddress entity,
        MessageIdMode mode, CancellationToken cancellationToken)
    {
        if (mode == MessageIdMode.New)
        {
            return (true, false);
        }

        bool duplicateDetection = await TargetRequiresDuplicateDetectionAsync(entity, cancellationToken);
        if (mode == MessageIdMode.Automatic)
        {
            return (duplicateDetection, false);
        }

        if (duplicateDetection && entity.IsSubscription)
        {
            throw new WriteRefusedException(
                WriteRefusal.KeptIdNotVerifiable,
                $"Keeping the message ID is refused for topic {entity.QueueOrTopic}: it has duplicate detection, " +
                "and a copy sent to a topic cannot be checked by a peek, so the broker could drop it unseen. Leave " +
                "newMessageId out, or set it to true.");
        }

        return (false, duplicateDetection);
    }

    /// <summary>
    /// One pass over the dead-letter queue that re-sends the given sequence numbers; the UI and the tools share it.
    /// </summary>
    private async Task<ResendResult> ResendPassAsync(
        EntityAddress entity,
        IReadOnlyCollection<long> sequenceNumbers,
        bool newMessageIds,
        bool verifyKeptId,
        CancellationToken cancellationToken)
    {
        Dictionary<long, ResendOutcome> outcomes = [];
        HashSet<long> wanted = [.. sequenceNumbers];
        List<ServiceBusReceivedMessage> toRelease = [];
        HashSet<long> seen = [];
        bool cancelled = false;
        string? error = null;
        // Verifying a kept ID can take 10 seconds a message, so only one lock is taken at a time: a lock that
        // expired before its turn would let the copy go out while the original can no longer be removed.
        int batchSize = verifyKeptId ? 1 : ReceiveBatchSize;

        await using ReceiverLease lease = new(CreateReceiver(entity, SubQueue.DeadLetter), logger);
        ServiceBusReceiver receiver = lease.Receiver;
        await using ServiceBusSender sender = client.CreateSender(entity.QueueOrTopic);
        try
        {
            // One pass over the dead-letter queue: it ends when every selected message is handled, the queue is
            // read to the end, or a message comes round again (its lock expired while the pass was running).
            bool wrapped = false;
            DateTimeOffset lastProgress = DateTimeOffset.UtcNow;
            while (wanted.Count > 0 && !wrapped && !cancelled && error is null)
            {
                IReadOnlyList<ServiceBusReceivedMessage> batch =
                    await receiver.ReceiveMessagesAsync(batchSize, ReceiveWait, cancellationToken);
                if (batch.Count == 0)
                {
                    // Empty can mean the emulator lags: go on while a selected message is still there to receive.
                    bool selectedRemain =
                        (await StillDeadLetteredAsync(entity, wanted, cancellationToken)).Count > 0;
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
                    else if (error is null && !cancelled && wanted.Remove(message.SequenceNumber))
                    {
                        ResendOutcome outcome;
                        try
                        {
                            outcome = await ResendOneAsync(receiver, sender, message, newMessageIds,
                                verifyKeptId ? entity : null);
                        }
                        catch (Exception exception)
                        {
                            // Not one of the failures a message's handling expects, so nothing is known about how
                            // far it got. The pass stops; the message keeps its outcome and is released at the end.
                            // Only the exception's type is used: its text is not known to be free of content.
                            string kind = exception.GetType().Name;
                            logger.LogWarning(
                                "Handling message {SequenceNumber} of {Entity} failed unexpectedly with {ExceptionType}; the re-send stops",
                                message.SequenceNumber, entity, kind);
                            outcomes[message.SequenceNumber] = new ResendOutcome(message.SequenceNumber,
                                ResendStatus.Failed,
                                $"Handling this message failed unexpectedly ({kind}), so it is not known whether its " +
                                "copy was sent or the dead letter removed. Check the queue and the dead-letter " +
                                "queue before re-sending it.");
                            toRelease.Add(message);
                            error = $"unexpected {kind} while handling message {message.SequenceNumber}";
                            continue;
                        }

                        outcomes[message.SequenceNumber] = outcome;
                        logger.LogDebug("Re-send from {Entity}: message {SequenceNumber} handled, {Handled} so far",
                            entity, message.SequenceNumber, outcomes.Count);
                        if (outcome.Status != ResendStatus.Resent)
                        {
                            // Still dead-lettered: held like the unselected ones, or it would be received again at
                            // once and end the pass as a message that came round.
                            toRelease.Add(message);
                        }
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
        catch (Exception exception) when (outcomes.Count > 0)
        {
            // Messages were already handled: keep their outcomes instead of turning the whole call into an error.
            logger.LogWarning(exception, "Re-send from {Entity} stopped on an error after {Handled} messages", entity,
                outcomes.Count);
            error = exception.Message;
        }
        finally
        {
            // Held until the pass ends so they are not received twice; abandoning raises their delivery count by one.
            foreach (ServiceBusReceivedMessage message in toRelease)
            {
                await AbandonQuietlyAsync(receiver, message);
            }
        }

        foreach (ResendOutcome outcome in await UnhandledOutcomesAsync(entity, wanted, cancelled, error is not null,
                     cancellationToken))
        {
            outcomes[outcome.SequenceNumber] = outcome;
        }

        // Every selected message has an outcome by now; the fallback only keeps a gap from costing the others.
        ResendResult result = new(
            [
                .. sequenceNumbers.Distinct().Select(sequence => outcomes.GetValueOrDefault(sequence)
                                                                 ?? new ResendOutcome(sequence,
                                                                     ResendStatus.NotProcessed, NoOutcomeText))
            ],
            cancelled,
            error);
        logger.LogInformation(
            "Re-sent {Resent} of {Selected} dead-lettered messages from {Entity}; {Released} released{Outcome}",
            result.Resent,
            result.Outcomes.Count,
            entity,
            toRelease.Count,
            cancelled ? "; cancelled before the rest" : error is not null ? "; stopped on an error" : "");
        return result;
    }

    /// <summary>
    /// What to report for the selected messages the pass did not receive. Not found only when a peek at the
    /// sequence number no longer finds the message; one that is still there was not processed and can be re-sent
    /// by calling again.
    /// </summary>
    private async Task<IReadOnlyList<ResendOutcome>> UnhandledOutcomesAsync(EntityAddress entity,
        IReadOnlySet<long> unhandled, bool cancelled, bool stoppedOnError, CancellationToken cancellationToken)
    {
        if (unhandled.Count == 0)
        {
            return [];
        }

        if (cancelled)
        {
            return [.. unhandled.Select(sequence => new ResendOutcome(sequence, ResendStatus.NotProcessed))];
        }

        if (stoppedOnError)
        {
            return
            [
                .. unhandled.Select(sequence => new ResendOutcome(sequence, ResendStatus.NotProcessed,
                    "The re-send stopped on an error before this message; nothing was sent for it."))
            ];
        }

        IReadOnlySet<long> stillThere;
        try
        {
            stillThere = await StillDeadLetteredAsync(entity, unhandled, cancellationToken);
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Could not check {Count} unreceived dead letters of {Entity}",
                unhandled.Count, entity);
            return
            [
                .. unhandled.Select(sequence => new ResendOutcome(sequence, ResendStatus.NotProcessed,
                    "Not received, and whether it is still dead-lettered could not be checked. Nothing was sent " +
                    "for it; peek the dead-letter queue and re-send it again if it is there."))
            ];
        }

        return
        [
            .. unhandled.Select(sequence => stillThere.Contains(sequence)
                ? new ResendOutcome(sequence, ResendStatus.NotProcessed,
                    "Not received before the pass ended, and still dead-lettered: it may be locked by another " +
                    "receiver, or the pass took longer than the message locks. Nothing was sent for it; re-send " +
                    "it again.")
                : new ResendOutcome(sequence, ResendStatus.NotFound))
        ];
    }

    /// <summary>
    /// Which of the sequence numbers are in the dead-letter queue now. A peek from a sequence number is exact,
    /// wherever the message sits in the queue.
    /// </summary>
    private async Task<IReadOnlySet<long>> StillDeadLetteredAsync(EntityAddress entity,
        IReadOnlySet<long> sequenceNumbers, CancellationToken cancellationToken)
    {
        HashSet<long> found = [];
        await using ServiceBusReceiver peeker = CreateReceiver(entity, SubQueue.DeadLetter);
        // Every sequence number up to this one is settled by the peeks so far.
        long covered = -1;
        foreach (long sequenceNumber in sequenceNumbers.Order())
        {
            if (sequenceNumber <= covered)
            {
                continue;
            }

            IReadOnlyList<ServiceBusReceivedMessage> batch =
                await peeker.PeekMessagesAsync(PeekBatchSize, sequenceNumber, cancellationToken);
            found.UnionWith(batch.Select(message => message.SequenceNumber).Where(sequenceNumbers.Contains));
            if (batch.Count == 0)
            {
                break;
            }

            covered = batch[^1].SequenceNumber;
        }

        return found;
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
    /// copy may have gone out, leaving the page must not skip the completion and leave a duplicate. With
    /// <c>verifyOn</c> set, the copy kept its ID on that queue with duplicate detection, and the original is removed
    /// only after the copy was seen there. A message that stays dead-lettered keeps its lock: the pass releases it
    /// when it ends.
    /// </summary>
    private async Task<ResendOutcome> ResendOneAsync(
        ServiceBusReceiver receiver,
        ServiceBusSender sender,
        ServiceBusReceivedMessage message,
        bool newMessageId,
        EntityAddress? verifyOn = null)
    {
        ServiceBusMessage copy = ResendCopy.Create(message, newMessageId);
        string? sentAs = newMessageId ? copy.MessageId : null;
        IReadOnlySet<long> alreadyThere = new HashSet<long>();
        if (verifyOn is not null)
        {
            try
            {
                alreadyThere = await SequenceNumbersWithIdAsync(verifyOn, copy.MessageId);
            }
            catch (Exception exception)
            {
                // Nothing was sent yet: give up on this message and leave it dead-lettered.
                logger.LogWarning(exception,
                    "Message {SequenceNumber} was not re-sent: the queue could not be peeked to verify the kept ID",
                    message.SequenceNumber);
                return new ResendOutcome(message.SequenceNumber, ResendStatus.Failed,
                    $"Not re-sent: the queue could not be peeked to verify the copy afterwards ({exception.Message}). " +
                    "The dead letter stays.");
            }
        }

        try
        {
            using CancellationTokenSource sendTimeout = new(MessageStepTimeout);
            await sender.SendMessageAsync(copy, sendTimeout.Token);
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Re-sending message {SequenceNumber} failed; it stays dead-lettered",
                message.SequenceNumber);
            return new ResendOutcome(message.SequenceNumber, ResendStatus.Failed, exception.Message);
        }

        if (verifyOn is not null)
        {
            bool arrived;
            try
            {
                arrived = await CopyArrivedAsync(verifyOn, copy.MessageId, alreadyThere);
            }
            catch (Exception exception)
            {
                // The copy went out, but whether it arrived is unknown: keep the dead letter, the safe side.
                logger.LogWarning(exception,
                    "The copy of message {SequenceNumber} was sent but could not be verified; it stays dead-lettered",
                    message.SequenceNumber);
                return new ResendOutcome(message.SequenceNumber, ResendStatus.ResentOriginalKept,
                    $"The copy was sent but could not be verified on the queue ({exception.Message}). The dead " +
                    "letter stays, and the queue may now hold the copy too.", sentAs);
            }

            if (!arrived)
            {
                logger.LogWarning(
                    "The copy of message {SequenceNumber} kept its message ID and was not seen; it stays dead-lettered",
                    message.SequenceNumber);
                return new ResendOutcome(message.SequenceNumber, ResendStatus.DroppedAsDuplicate,
                    "The copy was not seen on the queue within 10 seconds: either the broker dropped it as a " +
                    "duplicate (it kept the message ID, inside the duplicate detection window), or a consumer " +
                    "already received it. The dead letter stays. Check the queue and its consumer before re-sending " +
                    "with newMessageId true, which would otherwise process the message twice.");
            }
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
    /// Sequence numbers of the messages on the queue that already carry this message ID.
    /// </summary>
    private async Task<IReadOnlySet<long>> SequenceNumbersWithIdAsync(EntityAddress queue, string messageId)
    {
        using CancellationTokenSource timeout = new(MessageStepTimeout);
        List<ServiceBusReceivedMessage> messages =
            await PeekRawAsync(queue, SubQueueKind.Main, null, int.MaxValue, timeout.Token);
        return messages.Where(message => message.MessageId == messageId)
            .Select(message => message.SequenceNumber)
            .ToHashSet();
    }

    /// <summary>
    /// Peeks for a message with the ID that was not on the queue before the send, for up to
    /// <see cref="KeptIdArrivalWait"/>. Runs on its own timeout: the copy may already have gone out.
    /// </summary>
    private async Task<bool> CopyArrivedAsync(EntityAddress queue, string messageId, IReadOnlySet<long> alreadyThere)
    {
        DateTimeOffset until = DateTimeOffset.UtcNow + KeptIdArrivalWait;
        while (true)
        {
            IReadOnlySet<long> now = await SequenceNumbersWithIdAsync(queue, messageId);
            if (now.Any(sequenceNumber => !alreadyThere.Contains(sequenceNumber)))
            {
                return true;
            }

            if (DateTimeOffset.UtcNow >= until)
            {
                return false;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(500));
        }
    }

    public async Task<DeadLetterResult> DeadLetterAsync(
        EntityAddress entity,
        IReadOnlyCollection<long> sequenceNumbers,
        string reason,
        string? description,
        CancellationToken cancellationToken)
    {
        await guard.EnsureCanDeadLetterAsync(entity, reason, description, cancellationToken);
        return await DeadLetterGuardedAsync(entity, sequenceNumbers, reason, description, cancellationToken);
    }

    /// <summary>
    /// The dead-letter pass itself, for callers that have already passed the guard.
    /// </summary>
    private async Task<DeadLetterResult> DeadLetterGuardedAsync(
        EntityAddress entity,
        IReadOnlyCollection<long> sequenceNumbers,
        string reason,
        string? description,
        CancellationToken cancellationToken)
    {
        long[] selected = [.. sequenceNumbers.Distinct()];
        Dictionary<long, DeadLetterOutcome> outcomes = [];
        List<long> released = [];
        if (selected.Length == 0)
        {
            return new DeadLetterResult([], released, null);
        }

        string? forwardedTo =
            NullIfEmpty((await entities.GetPropertiesAsync(entity, cancellationToken)).ForwardDeadLetteredMessagesTo);
        HashSet<long> pending = await FrontToDeadLetterAsync(entity, selected, cancellationToken);
        foreach (long gone in selected.Where(sequence => !pending.Contains(sequence)))
        {
            outcomes[gone] = new DeadLetterOutcome(gone, DeadLetterStatus.NotFound);
        }

        bool cancelled = false;
        string? error = null;
        if (pending.Count > 0)
        {
            // Never more receives than messages selected: whatever else the queue hands out stays untouched.
            int budget = pending.Count;
            bool handled = false;
            await using ReceiverLease lease = new(CreateReceiver(entity, SubQueue.None), logger);
            ServiceBusReceiver receiver = lease.Receiver;
            try
            {
                DateTimeOffset lastProgress = DateTimeOffset.UtcNow;
                while (pending.Count > 0 && budget > 0)
                {
                    // Cancellation is honoured between receives only: a receive stopped half-way could leave
                    // messages locked. The receive wait bounds it.
                    cancellationToken.ThrowIfCancellationRequested();
                    IReadOnlyList<ServiceBusReceivedMessage> batch = await receiver.ReceiveMessagesAsync(
                        Math.Min(budget, ReceiveBatchSize), ReceiveWait, CancellationToken.None);
                    if (batch.Count == 0)
                    {
                        // Empty can mean the emulator lags: go on while a selected message is still there.
                        bool selectedRemain = (await PeekBySequenceAsync(entity, pending, cancellationToken))
                            .Values.Any(IsReceivable);
                        if (!selectedRemain || DateTimeOffset.UtcNow - lastProgress > StallLimit)
                        {
                            break;
                        }

                        continue;
                    }

                    lastProgress = DateTimeOffset.UtcNow;
                    budget -= batch.Count;
                    handled = true;
                    bool putBack = false;
                    // A received batch is finished whatever the caller does, so no message is left locked.
                    foreach (ServiceBusReceivedMessage message in batch)
                    {
                        if (pending.Remove(message.SequenceNumber))
                        {
                            DeadLetterOutcome outcome =
                                await DeadLetterOneAsync(receiver, message, reason, description);
                            outcomes[message.SequenceNumber] = outcome;
                            putBack |= outcome.Status == DeadLetterStatus.Failed;
                        }
                        else
                        {
                            // The queue changed after the check. Put back at once; this raises its delivery count.
                            await AbandonQuietlyAsync(receiver, message);
                            released.Add(message.SequenceNumber);
                            putBack = true;
                        }
                    }

                    if (putBack)
                    {
                        // A message put back is at the front again: another receive would take it once more.
                        break;
                    }
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                cancelled = true;
            }
            catch (Exception exception) when (handled)
            {
                // Messages were already handled: keep their outcomes instead of turning the call into an error.
                logger.LogWarning(exception, "Dead-lettering on {Entity} stopped on an error after {Handled} messages",
                    entity, outcomes.Count);
                error = exception.Message;
            }
        }

        foreach (DeadLetterOutcome outcome in await UnreceivedOutcomesAsync(entity, pending, cancelled,
                     error is not null, cancellationToken))
        {
            outcomes[outcome.SequenceNumber] = outcome;
        }

        DeadLetterResult result = new([.. selected.Select(sequence => outcomes[sequence])], released, forwardedTo,
            cancelled, error);
        // Neither the reason nor the description is logged: both are content.
        logger.LogInformation(
            "Dead-lettered {DeadLettered} of {Selected} selected messages on {Entity}; {Released} released{Outcome}",
            result.DeadLettered,
            selected.Length,
            entity,
            released.Count,
            cancelled ? "; cancelled before the rest" : error is not null ? "; stopped on an error" : "");
        return result;
    }

    public async Task<DeadLetterSelection> DeadLetterAsync(
        EntityAddress entity,
        MessageSelector selector,
        bool allMatches,
        string reason,
        string? description,
        CancellationToken cancellationToken)
    {
        await guard.EnsureCanDeadLetterAsync(entity, reason, description, cancellationToken);

        // Matches are found by peeking, which locks nothing.
        List<ServiceBusReceivedMessage> active =
            await PeekRawAsync(entity, SubQueueKind.Main, null, int.MaxValue, cancellationToken);
        List<ServiceBusReceivedMessage> matches = [.. active.Where(selector.Matches)];
        IReadOnlyDictionary<long, string> messageIds =
            matches.ToDictionary(message => message.SequenceNumber, message => message.MessageId);
        long[] sequenceNumbers = [.. matches.Select(message => message.SequenceNumber)];
        if (matches.Count == 0 || (matches.Count > 1 && !allMatches))
        {
            logger.LogInformation(
                "Dead-letter by {Selector} on {Entity}: {Matches} of {Scanned} messages match; nothing changed",
                selector.Kind, entity, matches.Count, active.Count);
            return new DeadLetterSelection(new DeadLetterResult([], [], null), active.Count, sequenceNumbers,
                messageIds);
        }

        DeadLetterResult result =
            await DeadLetterGuardedAsync(entity, sequenceNumbers, reason, description, cancellationToken);
        return new DeadLetterSelection(result, active.Count, sequenceNumbers, messageIds);
    }

    /// <summary>
    /// The selected messages that are in the queue, after checking that they are its first receivable ones. A
    /// selected message that is gone is left out; one that is scheduled or deferred, or any receivable message in
    /// front that was not selected, refuses the whole call. Nothing is received or locked here.
    /// </summary>
    private async Task<HashSet<long>> FrontToDeadLetterAsync(EntityAddress entity, long[] selected,
        CancellationToken cancellationToken)
    {
        Dictionary<long, ServiceBusReceivedMessage> present =
            await PeekBySequenceAsync(entity, selected.ToHashSet(), cancellationToken);
        foreach (long sequence in selected)
        {
            if (present.TryGetValue(sequence, out ServiceBusReceivedMessage? message) && !IsReceivable(message))
            {
                throw new WriteRefusedException(
                    WriteRefusal.NotReceivable,
                    $"Message {sequence} is {message.State.ToString().ToLowerInvariant()}; only active messages can be dead-lettered.");
            }
        }

        HashSet<long> front = [.. present.Keys];
        if (front.Count == 0)
        {
            return front;
        }

        // A peek returns messages in sequence order, which is the order a receive hands them out.
        long last = front.Max();
        int inFront = 0;
        bool capped = false;
        bool reachedLast = false;
        await using ServiceBusReceiver peeker = CreateReceiver(entity, SubQueue.None);
        long? from = null;
        while (!capped && !reachedLast)
        {
            IReadOnlyList<ServiceBusReceivedMessage> batch =
                await peeker.PeekMessagesAsync(PeekBatchSize, from, cancellationToken);
            if (batch.Count == 0)
            {
                break;
            }

            foreach (ServiceBusReceivedMessage message in batch)
            {
                if (message.SequenceNumber >= last)
                {
                    reachedLast = true;
                    break;
                }

                if (IsReceivable(message) && !front.Contains(message.SequenceNumber)
                                          && ++inFront == MessageCounts.Limit)
                {
                    capped = true;
                    break;
                }
            }

            from = batch[^1].SequenceNumber + 1;
        }

        if (inFront > 0)
        {
            string count = capped ? $"At least {inFront} messages are"
                : inFront == 1 ? "1 message is"
                : $"{inFront} messages are";
            throw new WriteRefusedException(
                WriteRefusal.NotAtFront,
                $"Only the messages at the front of {entity} can be dead-lettered. {count} in front of the selected " +
                "ones and not selected: select them too, or receive or purge them first.");
        }

        return front;
    }

    /// <summary>
    /// Dead-letters one received message on its own timeout, not the caller's token. A message the broker refuses
    /// is released, so it is not hidden until its lock expires.
    /// </summary>
    private async Task<DeadLetterOutcome> DeadLetterOneAsync(ServiceBusReceiver receiver,
        ServiceBusReceivedMessage message, string reason, string? description)
    {
        try
        {
            using CancellationTokenSource timeout = new(MessageStepTimeout);
            await receiver.DeadLetterMessageAsync(message, reason, description, timeout.Token);
            return new DeadLetterOutcome(message.SequenceNumber, DeadLetterStatus.DeadLettered);
        }
        catch (Exception exception)
        {
            // Only the type goes to the log and the outcome: the text is not known to be free of the reason.
            string kind = exception.GetType().Name;
            logger.LogWarning("Dead-lettering message {SequenceNumber} failed with {ExceptionType}",
                message.SequenceNumber, kind);
            await AbandonQuietlyAsync(receiver, message);
            ServiceBusFailureReason? busReason = (exception as ServiceBusException)?.Reason;
            if (exception is OperationCanceledException || busReason == ServiceBusFailureReason.ServiceTimeout)
            {
                // The broker may have applied it although the answer never came.
                return new DeadLetterOutcome(message.SequenceNumber, DeadLetterStatus.Failed,
                    "Dead-lettering it timed out; whether it was dead-lettered is not known. Peek the dead-letter " +
                    "queue before trying again.");
            }

            return new DeadLetterOutcome(message.SequenceNumber, DeadLetterStatus.Failed,
                busReason is not null
                    ? $"The broker refused to dead-letter it ({busReason}); it stays active."
                    : $"Dead-lettering it failed ({kind}); it stays active.");
        }
    }

    /// <summary>
    /// What to report for the selected messages the pass did not receive: not found only when a peek at the
    /// sequence number no longer finds the message.
    /// </summary>
    private async Task<IReadOnlyList<DeadLetterOutcome>> UnreceivedOutcomesAsync(EntityAddress entity,
        IReadOnlySet<long> unreceived, bool cancelled, bool stoppedOnError, CancellationToken cancellationToken)
    {
        if (unreceived.Count == 0)
        {
            return [];
        }

        if (cancelled)
        {
            return [.. unreceived.Select(sequence => new DeadLetterOutcome(sequence, DeadLetterStatus.NotProcessed))];
        }

        if (stoppedOnError)
        {
            return
            [
                .. unreceived.Select(sequence => new DeadLetterOutcome(sequence, DeadLetterStatus.NotProcessed,
                    "The action stopped on an error before this message; it was not changed."))
            ];
        }

        Dictionary<long, ServiceBusReceivedMessage> stillThere;
        try
        {
            stillThere = await PeekBySequenceAsync(entity, unreceived, cancellationToken);
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Could not check {Count} unreceived messages of {Entity}", unreceived.Count,
                entity);
            return
            [
                .. unreceived.Select(sequence => new DeadLetterOutcome(sequence, DeadLetterStatus.NotProcessed,
                    "Not received, and whether it is still in the queue could not be checked. Peek the queue and " +
                    "try again if it is there."))
            ];
        }

        return
        [
            .. unreceived.Select(sequence => stillThere.ContainsKey(sequence)
                ? new DeadLetterOutcome(sequence, DeadLetterStatus.NotProcessed,
                    "Not received, and still in the queue: it may be locked by another receiver, or another " +
                    "message was handed out in its place. It was not changed; try again.")
                : new DeadLetterOutcome(sequence, DeadLetterStatus.NotFound))
        ];
    }

    /// <summary>
    /// The messages with these sequence numbers that are in the active sub-queue now, whatever their state. A peek
    /// from a sequence number is exact, wherever the message sits in the queue.
    /// </summary>
    private async Task<Dictionary<long, ServiceBusReceivedMessage>> PeekBySequenceAsync(EntityAddress entity,
        IReadOnlySet<long> sequenceNumbers, CancellationToken cancellationToken)
    {
        Dictionary<long, ServiceBusReceivedMessage> found = [];
        await using ServiceBusReceiver peeker = CreateReceiver(entity, SubQueue.None);
        // Every sequence number up to this one is settled by the peeks so far.
        long covered = -1;
        foreach (long sequenceNumber in sequenceNumbers.Order())
        {
            if (sequenceNumber <= covered)
            {
                continue;
            }

            IReadOnlyList<ServiceBusReceivedMessage> batch =
                await peeker.PeekMessagesAsync(PeekBatchSize, sequenceNumber, cancellationToken);
            foreach (ServiceBusReceivedMessage message in batch.Where(message =>
                         sequenceNumbers.Contains(message.SequenceNumber)))
            {
                found[message.SequenceNumber] = message;
            }

            if (batch.Count == 0)
            {
                break;
            }

            covered = batch[^1].SequenceNumber;
        }

        return found;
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

    /// <summary>
    /// Owns a receiver that has received: closing it drains the link, which can time out on the emulator after a
    /// cancelled receive. A failed close is logged and swallowed, so it never replaces the result; any lock the
    /// receiver still held simply expires.
    /// </summary>
    private sealed class ReceiverLease(ServiceBusReceiver receiver, ILogger logger) : IAsyncDisposable
    {
        public ServiceBusReceiver Receiver { get; } = receiver;

        public async ValueTask DisposeAsync()
        {
            try
            {
                await Receiver.DisposeAsync();
            }
            catch (Exception exception)
            {
                logger.LogWarning(exception, "Closing the receiver of {Entity} failed; its locks expire on their own",
                    Receiver.EntityPath);
            }
        }
    }

    private ServiceBusReceiver CreateReceiver(EntityAddress entity, SubQueue subQueue)
    {
        ServiceBusReceiverOptions options = new() { SubQueue = subQueue };
        return entity.Subscription is { } subscription
            ? client.CreateReceiver(entity.QueueOrTopic, subscription, options)
            : client.CreateReceiver(entity.QueueOrTopic, options);
    }
}
