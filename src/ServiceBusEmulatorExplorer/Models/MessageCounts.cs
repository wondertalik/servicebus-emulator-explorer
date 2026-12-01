using System.Globalization;

namespace ServiceBusEmulatorExplorer.Models;

/// <summary>
/// A counted number of messages; capped when the sub-queue holds more than the count limit.
/// </summary>
public sealed record MessageCount(long Value, bool Capped)
{
    public static readonly MessageCount Zero = new(0, false);

    public override string ToString()
    {
        string value = Value.ToString(CultureInfo.InvariantCulture);
        return Capped ? $"{value}+" : value;
    }
}

/// <summary>
/// Message counts computed by peeking: active and scheduled by message state, dead-letter from the sub-queue.
/// </summary>
public sealed record MessageCounts(MessageCount Active, MessageCount Scheduled, MessageCount DeadLetter)
{
    /// <summary>
    /// Most messages counted per sub-queue; beyond it the count shows as capped.
    /// </summary>
    public const int Limit = 1000;

    public MessageCount Total => new(
        Active.Value + Scheduled.Value + DeadLetter.Value,
        Active.Capped || Scheduled.Capped || DeadLetter.Capped);
}
