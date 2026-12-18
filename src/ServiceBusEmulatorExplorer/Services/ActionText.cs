using ServiceBusEmulatorExplorer.Models;

namespace ServiceBusEmulatorExplorer.Services;

/// <summary>
/// The words the pages use for the result of an action: a count of messages and what happened to one message.
/// </summary>
public static class ActionText
{
    public static string Plural(long count)
    {
        return count == 1 ? "1 message" : $"{count} messages";
    }

    public static string Describe(ResendOutcome outcome)
    {
        return outcome.Status switch
        {
            ResendStatus.Resent => ResentText(outcome),
            ResendStatus.ResentOriginalKept =>
                $"{ResentText(outcome)}, but the dead-lettered original could not be removed; it is now on the entity and still in the dead-letter queue ({outcome.Error})",
            ResendStatus.NotFound => "not found in the dead-letter queue; nothing changed",
            ResendStatus.NotProcessed when outcome.Error is { } reason => $"not processed: {reason}",
            ResendStatus.NotProcessed => "not processed: the re-send was stopped first; it stays dead-lettered",
            _ => $"failed, it stays dead-lettered ({outcome.Error})"
        };
    }

    public static string Describe(DeadLetterOutcome outcome)
    {
        return outcome.Status switch
        {
            DeadLetterStatus.DeadLettered => "dead-lettered",
            DeadLetterStatus.NotFound => "not found in the queue; nothing changed",
            DeadLetterStatus.NotProcessed when outcome.Error is { } reason => $"not processed: {reason}",
            DeadLetterStatus.NotProcessed => "not processed: the action was stopped first; it stays active",
            _ => $"failed: {outcome.Error}"
        };
    }

    private static string ResentText(ResendOutcome outcome)
    {
        return outcome.NewMessageId is { } newId ? $"re-sent as {newId}" : "re-sent";
    }
}
