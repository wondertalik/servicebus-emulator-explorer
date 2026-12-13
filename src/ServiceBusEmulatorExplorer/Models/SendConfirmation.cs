namespace ServiceBusEmulatorExplorer.Models;

/// <summary>
/// What a page shows after a send: a toast title and text that name the target, never the message.
/// </summary>
public sealed record SendConfirmation(string Title, string Text);
