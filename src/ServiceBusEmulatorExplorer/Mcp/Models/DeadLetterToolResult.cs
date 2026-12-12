using ServiceBusEmulatorExplorer.Models;

namespace ServiceBusEmulatorExplorer.Mcp.Models;

/// <summary>
/// Result of <c>dead_letter_message</c>. <see cref="NotFound"/> is true when no message matched; several matches
/// without <c>allMatches</c> change nothing and are listed in <see cref="Matches"/>. <see cref="Released"/> lists
/// messages that were received without being selected and put back; <see cref="ForwardedTo"/> is set when the
/// entity forwards its dead-lettered messages. <see cref="Note"/> says how to go on.
/// </summary>
public sealed record DeadLetterToolResult(
    string Entity,
    int DeadLettered,
    bool NotFound,
    int Scanned,
    IReadOnlyList<long> Matches,
    string? ForwardedTo,
    IReadOnlyList<long> Released,
    string? Note,
    IReadOnlyList<DeadLetterToolOutcome> Outcomes);

/// <summary>
/// What happened to one selected message: its status, its message ID and, when it was not dead-lettered, why.
/// </summary>
public sealed record DeadLetterToolOutcome(long SequenceNumber, string Status, string? MessageId, string? Error)
{
    public static DeadLetterToolOutcome From(DeadLetterOutcome outcome, IReadOnlyDictionary<long, string> messageIds)
    {
        return new DeadLetterToolOutcome(
            outcome.SequenceNumber,
            StatusName(outcome.Status),
            messageIds.GetValueOrDefault(outcome.SequenceNumber),
            outcome.Error);
    }

    /// <summary>
    /// The wire name of a status, written out so that renaming an enum member cannot change it.
    /// </summary>
    public static string StatusName(DeadLetterStatus status)
    {
        return status switch
        {
            DeadLetterStatus.DeadLettered => "deadLettered",
            DeadLetterStatus.NotFound => "notFound",
            DeadLetterStatus.Failed => "failed",
            DeadLetterStatus.NotProcessed => "notProcessed",
            _ => throw new ArgumentOutOfRangeException(nameof(status))
        };
    }
}
