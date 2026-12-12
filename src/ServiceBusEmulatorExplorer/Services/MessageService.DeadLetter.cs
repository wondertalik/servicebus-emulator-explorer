using Azure.Messaging.ServiceBus;
using ServiceBusEmulatorExplorer.Models;

namespace ServiceBusEmulatorExplorer.Services;

/// <summary>
/// The dead-letter action: moves the messages at the front of a queue or subscription to its dead-letter queue.
/// </summary>
public sealed partial class MessageService
{
    public async Task<DeadLetterResult> DeadLetterAsync(
        EntityAddress entity,
        IReadOnlyCollection<long> sequenceNumbers,
        string reason,
        string? description,
        CancellationToken cancellationToken)
    {
        EntityProperties properties =
            await guard.EnsureCanDeadLetterAsync(entity, reason, description, cancellationToken);
        return await DeadLetterGuardedAsync(entity, sequenceNumbers, reason, description,
            properties.ForwardDeadLetteredMessagesTo, cancellationToken);
    }

    /// <summary>
    /// The dead-letter pass itself, for callers that have already passed the guard, which also read where the
    /// entity forwards its dead-lettered messages.
    /// </summary>
    private async Task<DeadLetterResult> DeadLetterGuardedAsync(
        EntityAddress entity,
        IReadOnlyCollection<long> sequenceNumbers,
        string reason,
        string? description,
        string? forwardedTo,
        CancellationToken cancellationToken)
    {
        long[] selected = [.. sequenceNumbers.Distinct()];
        Dictionary<long, DeadLetterOutcome> outcomes = [];
        List<long> released = [];
        if (selected.Length == 0)
        {
            return new DeadLetterResult([], released, null);
        }

        forwardedTo = NullIfEmpty(forwardedTo);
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
            int received = 0;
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
                        bool selectedRemain =
                            (await PeekBySequenceAsync(entity, SubQueue.None, pending, cancellationToken))
                            .Values.Any(IsReceivable);
                        if (!selectedRemain || DateTimeOffset.UtcNow - lastProgress > StallLimit)
                        {
                            break;
                        }

                        continue;
                    }

                    lastProgress = DateTimeOffset.UtcNow;
                    budget -= batch.Count;
                    received += batch.Count;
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
            catch (Exception exception) when (received > 0)
            {
                // Messages were already handled: keep their outcomes instead of turning the call into an error.
                logger.LogWarning(exception, "Dead-lettering on {Entity} stopped on an error after {Handled} messages",
                    entity, received);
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
        EntityProperties properties =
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
            await DeadLetterGuardedAsync(entity, sequenceNumbers, reason, description,
                properties.ForwardDeadLetteredMessagesTo, cancellationToken);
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
            await PeekBySequenceAsync(entity, SubQueue.None, selected.ToHashSet(), cancellationToken);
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
            stillThere = await PeekBySequenceAsync(entity, SubQueue.None, unreceived, cancellationToken);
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
}
