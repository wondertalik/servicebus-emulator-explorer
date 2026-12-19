namespace ServiceBusEmulatorExplorer.Models;

/// <summary>
/// What the detail panel shows for the received messages: the one message to show, if there is one, and how many
/// rows are checked.
/// </summary>
public sealed record ReceivedSelection(ReceivedMessage? Open, int CheckedCount, int RowCount);
