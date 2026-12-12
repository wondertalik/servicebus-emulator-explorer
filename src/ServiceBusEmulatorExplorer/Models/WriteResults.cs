namespace ServiceBusEmulatorExplorer.Models;

/// <summary>
/// Outcome of a purge: how many messages were removed; cancelled when it was stopped, incomplete when the emulator
/// stopped handing out messages that a peek still finds. <see cref="Error"/> is set when it stopped on an error
/// after it had removed messages.
/// </summary>
public sealed record PurgeResult(int Removed, bool Cancelled, bool Incomplete = false, string? Error = null);

public enum ResendStatus
{
    /// <summary>
    /// The copy was sent and the dead-lettered original removed.
    /// </summary>
    Resent,

    /// <summary>
    /// The copy was sent, but removing the original failed: the message is now on the entity and still dead-lettered.
    /// </summary>
    ResentOriginalKept,

    /// <summary>
    /// The send failed; the original stays dead-lettered.
    /// </summary>
    Failed,

    /// <summary>
    /// The sequence number is not in the dead-letter queue.
    /// </summary>
    NotFound,

    /// <summary>
    /// The re-send was cancelled before this message; it stays dead-lettered.
    /// </summary>
    NotProcessed,

    /// <summary>
    /// The copy kept the message ID and was not seen on the queue in time: the broker dropped it as a duplicate, or a
    /// consumer received it first. The original stays dead-lettered.
    /// </summary>
    DroppedAsDuplicate
}

/// <summary>
/// How a re-send chooses the copy's message ID.
/// </summary>
public enum MessageIdMode
{
    /// <summary>
    /// A new ID when the target has duplicate detection, the original ID otherwise.
    /// </summary>
    Automatic,

    /// <summary>
    /// Always a new ID.
    /// </summary>
    New,

    /// <summary>
    /// Keep the original ID; on a queue with duplicate detection the original is removed only after the copy was
    /// seen there.
    /// </summary>
    Keep
}

/// <summary>
/// What happened to one selected dead-lettered message. <see cref="NewMessageId"/> is the message ID the copy was sent
/// with when it differs from the original's; null when the copy kept the original ID or was not sent.
/// </summary>
public sealed record ResendOutcome(
    long SequenceNumber,
    ResendStatus Status,
    string? Error = null,
    string? NewMessageId = null);

/// <summary>
/// Outcome of a re-send by selector: how many dead letters were examined, which matched (with their message IDs),
/// and what happened to each one re-sent. <see cref="Result"/> has no outcomes when nothing was re-sent.
/// </summary>
public sealed record ResendSelection(
    ResendResult Result,
    int Scanned,
    IReadOnlyList<long> Matches,
    IReadOnlyDictionary<long, string> MessageIds,
    bool NewMessageIds);

/// <summary>
/// Outcome of a re-send: one entry per selected sequence number, in the order they were selected; cancelled when it
/// was stopped before every selected message was handled. <see cref="Error"/> is set when the pass stopped on an
/// error after it had handled messages; the rest are then not processed.
/// </summary>
public sealed record ResendResult(IReadOnlyList<ResendOutcome> Outcomes, bool Cancelled = false, string? Error = null)
{
    /// <summary>
    /// Copies sent, including those whose original could not be removed.
    /// </summary>
    public int Resent => Outcomes.Count(outcome =>
        outcome.Status is ResendStatus.Resent or ResendStatus.ResentOriginalKept);

    public bool AllResent => Outcomes.All(outcome => outcome.Status == ResendStatus.Resent);
}

public enum DeadLetterStatus
{
    /// <summary>
    /// The message was moved to the dead-letter queue.
    /// </summary>
    DeadLettered,

    /// <summary>
    /// The message is no longer in the queue.
    /// </summary>
    NotFound,

    /// <summary>
    /// The broker refused to dead-letter the message; it stays active.
    /// </summary>
    Failed,

    /// <summary>
    /// Nothing was done for the message: the action was cancelled or stopped, or the message was not received.
    /// </summary>
    NotProcessed
}

/// <summary>
/// What happened to one message selected for dead-lettering.
/// </summary>
public sealed record DeadLetterOutcome(long SequenceNumber, DeadLetterStatus Status, string? Error = null);

/// <summary>
/// Outcome of dead-lettering the messages at the front of a queue or subscription. <see cref="Released"/> lists
/// messages that were received without being selected and put back at once, which raises their delivery count.
/// <see cref="ForwardedTo"/> is set when the entity forwards its dead-lettered messages.
/// </summary>
public sealed record DeadLetterResult(
    IReadOnlyList<DeadLetterOutcome> Outcomes,
    IReadOnlyList<long> Released,
    string? ForwardedTo,
    bool Cancelled = false,
    string? Error = null)
{
    public int DeadLettered => Outcomes.Count(outcome => outcome.Status == DeadLetterStatus.DeadLettered);
}

/// <summary>
/// A dead-letter action by selector: its result, the number of messages examined and the matches. Nothing is
/// changed when nothing matches, or when several match and not all were asked for.
/// </summary>
public sealed record DeadLetterSelection(
    DeadLetterResult Result,
    int Scanned,
    IReadOnlyList<long> Matches,
    IReadOnlyDictionary<long, string> MessageIds);
