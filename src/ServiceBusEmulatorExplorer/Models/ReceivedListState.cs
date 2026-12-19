namespace ServiceBusEmulatorExplorer.Models;

/// <summary>
/// What the page needs to know of the list of received messages: the one message to show, if there is one, how
/// many rows are checked and how many rows there are.
/// </summary>
public sealed record ReceivedListState(ReceivedMessage? Open, int CheckedCount, int RowCount);
