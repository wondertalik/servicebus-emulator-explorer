using Azure.Messaging.ServiceBus;
using ServiceBusEmulatorExplorer.Models;

namespace ServiceBusEmulatorExplorer.Services;

/// <summary>
/// Receive mode: messages received under a lock and held until the page settles or releases them.
/// </summary>
public sealed partial class MessageService
{
    public async Task<IReceivedBatch> ReceiveAsync(
        EntityAddress entity,
        SubQueueKind subQueue,
        ReceiveOptions options,
        CancellationToken cancellationToken)
    {
        await guard.EnsureCanReceiveAsync(entity, options, cancellationToken);
        ReceivedBatch batch = new(guard, logger, mode => CreateReceiver(entity, ToSubQueue(subQueue), mode), entity,
            subQueue);
        try
        {
            await batch.ReceiveMoreAsync(options, cancellationToken);
            return batch;
        }
        catch
        {
            // Closing the receiver releases whatever the broker had already handed to it.
            await batch.DisposeAsync();
            throw;
        }
    }

    /// <summary>
    /// The one receiver that stays open after its operation: it has to, because a lock can only be settled over
    /// the link that received the message. Calls on it run one at a time.
    /// </summary>
    private sealed class ReceivedBatch(
        WriteGuard guard,
        ILogger logger,
        Func<ServiceBusReceiveMode, ServiceBusReceiver> createReceiver,
        EntityAddress entity,
        SubQueueKind subQueue)
        : IReceivedBatch
    {
        private readonly SemaphoreSlim _gate = new(1, 1);

        private readonly List<Held> _held = [];

        private ReceiverLease? _lease;

        private int _disposed;

        public EntityAddress Entity => entity;

        public SubQueueKind SubQueue => subQueue;

        public IReadOnlyList<ReceivedMessage> Messages
        {
            get
            {
                DateTimeOffset now = DateTimeOffset.UtcNow;
                lock (_held)
                {
                    return
                    [
                        .. _held.Select(held => new ReceivedMessage(held.Detail, held.StatusAt(now), held.LockedUntil,
                            held.Error))
                    ];
                }
            }
        }

        public async Task<int> ReceiveMoreAsync(ReceiveOptions options, CancellationToken cancellationToken)
        {
            guard.EnsureWritable();
            await _gate.WaitAsync(cancellationToken);
            try
            {
                ObjectDisposedException.ThrowIf(_disposed != 0, this);
                DateTimeOffset now = DateTimeOffset.UtcNow;
                lock (_held)
                {
                    WriteGuard.ValidateReceiveOptions(options, _held.Count(held => held.MayBeLockedAt(now)));
                    _held.RemoveAll(held => !held.MayBeLockedAt(now));
                }

                IReadOnlyList<ServiceBusReceivedMessage> received;
                if (options.Mode == ReceiveKind.ReceiveAndDelete)
                {
                    // Nothing to settle afterwards, so this receiver does not outlive the call.
                    await using ReceiverLease deleting =
                        new(createReceiver(ServiceBusReceiveMode.ReceiveAndDelete), logger);
                    received = await deleting.Receiver.ReceiveMessagesAsync(options.MaxMessages, options.MaxWait,
                        cancellationToken);
                }
                else
                {
                    _lease ??= new ReceiverLease(createReceiver(ServiceBusReceiveMode.PeekLock), logger);
                    received = await _lease.Receiver.ReceiveMessagesAsync(options.MaxMessages, options.MaxWait,
                        cancellationToken);
                }

                lock (_held)
                {
                    _held.AddRange(received.Select(message => new Held(message, ToDetail(message), options.Mode)));
                }

                logger.LogInformation("Received {Count} messages from {Entity} {SubQueue} in {Mode} mode",
                    received.Count, entity, subQueue, options.Mode);
                return received.Count;
            }
            finally
            {
                _gate.Release();
            }
        }

        public Task<IReadOnlyList<SettleOutcome>> CompleteAsync(IReadOnlyCollection<long> sequenceNumbers,
            CancellationToken cancellationToken)
        {
            return SettleAsync(sequenceNumbers, "Completing", ReceivedStatus.Completed,
                (receiver, message, token) => receiver.CompleteMessageAsync(message, token), cancellationToken);
        }

        public Task<IReadOnlyList<SettleOutcome>> AbandonAsync(IReadOnlyCollection<long> sequenceNumbers,
            CancellationToken cancellationToken)
        {
            return SettleAsync(sequenceNumbers, "Abandoning", ReceivedStatus.Abandoned,
                (receiver, message, token) => receiver.AbandonMessageAsync(message, cancellationToken: token),
                cancellationToken);
        }

        public async Task<HeldDeadLetterResult> DeadLetterAsync(IReadOnlyCollection<long> sequenceNumbers,
            string reason, string? description, CancellationToken cancellationToken)
        {
            if (subQueue == SubQueueKind.DeadLetter)
            {
                throw new WriteRefusedException(WriteRefusal.AlreadyDeadLettered,
                    $"These messages are already in the dead-letter queue of {entity}.");
            }

            EntityProperties properties =
                await guard.EnsureCanDeadLetterAsync(entity, reason, description, cancellationToken);
            IReadOnlyList<SettleOutcome> outcomes = await SettleAsync(sequenceNumbers, "Dead-lettering",
                ReceivedStatus.DeadLettered,
                (receiver, message, token) => receiver.DeadLetterMessageAsync(message, reason, description, token),
                cancellationToken);
            return new HeldDeadLetterResult(outcomes, NullIfEmpty(properties.ForwardDeadLetteredMessagesTo));
        }

        /// <summary>
        /// Runs one action per message, each on its own timeout. The caller's cancellation is honoured between
        /// messages: the ones not reached stay locked and get no outcome.
        /// </summary>
        private async Task<IReadOnlyList<SettleOutcome>> SettleAsync(
            IReadOnlyCollection<long> sequenceNumbers,
            string action,
            ReceivedStatus done,
            Func<ServiceBusReceiver, ServiceBusReceivedMessage, CancellationToken, Task> settle,
            CancellationToken cancellationToken)
        {
            guard.EnsureWritable();
            List<SettleOutcome> outcomes = [];
            await _gate.WaitAsync(cancellationToken);
            try
            {
                ObjectDisposedException.ThrowIf(_disposed != 0, this);
                foreach (long sequenceNumber in sequenceNumbers.Distinct())
                {
                    if (cancellationToken.IsCancellationRequested)
                    {
                        break;
                    }

                    Held? held;
                    lock (_held)
                    {
                        held = _held.Find(item => item.Detail.SequenceNumber == sequenceNumber);
                    }

                    if (held is not { Status: ReceivedStatus.Locked } || _lease is null)
                    {
                        outcomes.Add(new SettleOutcome(sequenceNumber, ReceivedStatus.Failed,
                            "This page does not hold a lock on it."));
                        continue;
                    }

                    (ReceivedStatus status, string? error) =
                        await SettleOneAsync(_lease.Receiver, held.Raw, action, done, settle);
                    lock (_held)
                    {
                        held.Status = status;
                        held.Error = error;
                    }

                    outcomes.Add(new SettleOutcome(sequenceNumber, status, error));
                }

                logger.LogInformation(
                    "{Action} held messages of {Entity} {SubQueue}: {Done} of {Count} done", action, entity, subQueue,
                    outcomes.Count(outcome => outcome.Status == done), outcomes.Count);
                return outcomes;
            }
            finally
            {
                _gate.Release();
            }
        }

        private async Task<(ReceivedStatus Status, string? Error)> SettleOneAsync(
            ServiceBusReceiver receiver,
            ServiceBusReceivedMessage message,
            string action,
            ReceivedStatus done,
            Func<ServiceBusReceiver, ServiceBusReceivedMessage, CancellationToken, Task> settle)
        {
            try
            {
                using CancellationTokenSource timeout = new(MessageStepTimeout);
                await settle(receiver, message, timeout.Token);
                return (done, null);
            }
            catch (Exception exception)
            {
                // Only the type goes to the log and the outcome: the text is not known to be free of content.
                string kind = exception.GetType().Name;
                logger.LogWarning("{Action} message {SequenceNumber} failed with {ExceptionType}", action,
                    message.SequenceNumber, kind);
                ServiceBusFailureReason? reason = (exception as ServiceBusException)?.Reason;
                if (reason == ServiceBusFailureReason.MessageLockLost)
                {
                    return (ReceivedStatus.LockExpired,
                        "Its lock expired before the action; the message is available again and was not changed.");
                }

                if (exception is OperationCanceledException || reason == ServiceBusFailureReason.ServiceTimeout)
                {
                    // The broker may have applied it although the answer never came.
                    return (ReceivedStatus.Failed,
                        $"{action} it timed out; whether it worked is not known. Peek the entity to see where " +
                        "the message is.");
                }

                return (ReceivedStatus.Failed,
                    $"{action} it failed ({(reason is not null ? reason.ToString() : kind)}); it stays locked " +
                    "until its lock runs out or this page lets go of it.");
            }
        }

        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            // Not the caller's token: the page is going away, and its locks must not stay behind.
            await _gate.WaitAsync();
            try
            {
                if (_lease is null)
                {
                    return;
                }

                Held[] unsettled;
                lock (_held)
                {
                    unsettled = [.. _held.Where(held => held.Status is ReceivedStatus.Locked or ReceivedStatus.Failed)];
                }

                using CancellationTokenSource timeout = new(MessageStepTimeout);
                int released = 0;
                foreach (Held held in unsettled)
                {
                    try
                    {
                        await _lease.Receiver.AbandonMessageAsync(held.Raw, cancellationToken: timeout.Token);
                        released++;
                    }
                    catch (Exception exception)
                    {
                        logger.LogDebug(
                            "Releasing message {SequenceNumber} failed with {ExceptionType}; its lock will expire",
                            held.Detail.SequenceNumber, exception.GetType().Name);
                    }
                }

                await _lease.DisposeAsync();
                logger.LogInformation("Released {Released} of {Count} held messages of {Entity} {SubQueue}",
                    released, unsettled.Length, entity, subQueue);
            }
            finally
            {
                _gate.Release();
            }
        }

        private sealed class Held(ServiceBusReceivedMessage raw, MessageDetail detail, ReceiveKind mode)
        {
            public ServiceBusReceivedMessage Raw { get; } = raw;

            public MessageDetail Detail { get; } = detail;

            public DateTimeOffset? LockedUntil { get; } = mode == ReceiveKind.PeekLock ? raw.LockedUntil : null;

            public ReceivedStatus Status { get; set; } =
                mode == ReceiveKind.PeekLock ? ReceivedStatus.Locked : ReceivedStatus.Removed;

            public string? Error { get; set; }

            /// <summary>
            /// The status as the page shows it: a lock whose time has passed counts as expired without a call.
            /// </summary>
            public ReceivedStatus StatusAt(DateTimeOffset now)
            {
                return Status == ReceivedStatus.Locked && LockedUntil <= now ? ReceivedStatus.LockExpired : Status;
            }

            /// <summary>
            /// True while the broker may still hold the lock: the message is locked, or an action on it failed and
            /// its lock time has not passed. Such a message is kept, so that letting go of the handle releases it.
            /// </summary>
            public bool MayBeLockedAt(DateTimeOffset now)
            {
                return Status is ReceivedStatus.Locked or ReceivedStatus.Failed && LockedUntil > now;
            }
        }
    }
}
