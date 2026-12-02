using ServiceBusEmulatorExplorer.Models;

namespace ServiceBusEmulatorExplorer.Mcp.Models;

/// <summary>
/// Result of <c>resend_dead_letter</c>. <see cref="NotFound"/> is true when no dead letter matched; several matches
/// without <c>allMatches</c> re-send nothing and are listed in <see cref="Matches"/>; <see cref="Note"/> says how to
/// go on in both cases. <see cref="MessageIdMode"/> is the mode asked for (automatic, new or keep) and
/// <see cref="NewMessageIds"/> says whether the copies got new message IDs.
/// </summary>
public sealed record ResendToolResult(
    string Entity,
    string Target,
    int Resent,
    bool NotFound,
    int Scanned,
    IReadOnlyList<long> Matches,
    string MessageIdMode,
    bool NewMessageIds,
    string? Note,
    IReadOnlyList<ResendToolOutcome> Outcomes)
{
    /// <summary>
    /// The wire name of a mode, written out so that renaming an enum member cannot change it.
    /// </summary>
    public static string MessageIdModeName(ServiceBusEmulatorExplorer.Models.MessageIdMode mode)
    {
        return mode switch
        {
            ServiceBusEmulatorExplorer.Models.MessageIdMode.Automatic => "automatic",
            ServiceBusEmulatorExplorer.Models.MessageIdMode.New => "new",
            ServiceBusEmulatorExplorer.Models.MessageIdMode.Keep => "keep",
            _ => throw new ArgumentOutOfRangeException(nameof(mode))
        };
    }
}

/// <summary>
/// What happened to one dead letter: its status, its message ID and, when the copy got one, the new message ID.
/// </summary>
public sealed record ResendToolOutcome(
    long SequenceNumber,
    string Status,
    string? OriginalMessageId,
    string? NewMessageId,
    string? Error)
{
    public static ResendToolOutcome From(ResendOutcome outcome, IReadOnlyDictionary<long, string> messageIds)
    {
        return new ResendToolOutcome(
            outcome.SequenceNumber,
            StatusName(outcome.Status),
            messageIds.GetValueOrDefault(outcome.SequenceNumber),
            outcome.NewMessageId,
            outcome.Error);
    }

    public static string StatusName(ResendStatus status)
    {
        return status switch
        {
            ResendStatus.Resent => "resent",
            ResendStatus.ResentOriginalKept => "resentOriginalKept",
            ResendStatus.Failed => "failed",
            ResendStatus.NotFound => "notFound",
            ResendStatus.DroppedAsDuplicate => "droppedAsDuplicate",
            _ => "notProcessed"
        };
    }
}
