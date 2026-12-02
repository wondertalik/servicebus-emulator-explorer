namespace ServiceBusEmulatorExplorer.Models;

/// <summary>
/// Outcome of a purge: how many messages were removed; cancelled when it was stopped, incomplete when the emulator
/// stopped handing out messages that a peek still finds.
/// </summary>
public sealed record PurgeResult(int Removed, bool Cancelled, bool Incomplete = false);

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
    NotProcessed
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
/// Outcome of a re-send: one entry per selected sequence number, in the order they were selected; cancelled when it
/// was stopped before every selected message was handled.
/// </summary>
public sealed record ResendResult(IReadOnlyList<ResendOutcome> Outcomes, bool Cancelled = false)
{
    /// <summary>
    /// Copies sent, including those whose original could not be removed.
    /// </summary>
    public int Resent => Outcomes.Count(outcome =>
        outcome.Status is ResendStatus.Resent or ResendStatus.ResentOriginalKept);

    public bool AllResent => Outcomes.All(outcome => outcome.Status == ResendStatus.Resent);
}
