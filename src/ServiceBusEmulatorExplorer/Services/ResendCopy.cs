using Azure.Messaging.ServiceBus;

namespace ServiceBusEmulatorExplorer.Services;

/// <summary>
/// Builds the copy a re-send sends for a dead-lettered message.
/// </summary>
public static class ResendCopy
{
    /// <summary>
    /// Application property that keeps the dead letter's message ID when the copy gets a new one.
    /// </summary>
    public const string OriginalMessageIdProperty = "OriginalMessageId";

    /// <summary>
    /// Copies body and properties without the dead-letter reason and description. With
    /// <paramref name="newMessageId"/> the copy gets a new message ID and the original ID is kept in
    /// <see cref="OriginalMessageIdProperty"/>; a value already there from an earlier re-send is kept, so it always
    /// names the first ID.
    /// </summary>
    public static ServiceBusMessage Create(ServiceBusReceivedMessage message, bool newMessageId)
    {
        ServiceBusMessage copy = new(message);
        copy.ApplicationProperties.Remove("DeadLetterReason");
        copy.ApplicationProperties.Remove("DeadLetterErrorDescription");
        if (newMessageId)
        {
            copy.ApplicationProperties.TryAdd(OriginalMessageIdProperty, message.MessageId);
            copy.MessageId = Guid.NewGuid().ToString();
        }

        return copy;
    }
}
