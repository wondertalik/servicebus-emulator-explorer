namespace ServiceBusEmulatorExplorer.Mcp.Models;

/// <summary>
/// Result of <c>purge</c>: how many messages were removed, and whether the sub-queue is now empty of receivable
/// messages. <see cref="Note"/> explains an incomplete purge.
/// </summary>
public sealed record PurgeToolResult(string Entity, string SubQueue, int Removed, bool Complete, string? Note);
