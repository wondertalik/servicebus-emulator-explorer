using System.ComponentModel;
using ModelContextProtocol.Server;
using ServiceBusEmulatorExplorer.Mcp.Models;
using ServiceBusEmulatorExplorer.Models;
using ServiceBusEmulatorExplorer.Services;

namespace ServiceBusEmulatorExplorer.Mcp;

/// <summary>
/// <c>peek_messages</c>.
/// </summary>
[McpServerToolType]
public sealed class MessageTools(IMessageService messages, ILogger<MessageTools> logger)
{
    public const int DefaultMaxCount = 10;

    public const int MaxMaxCount = 100;

    public const int DefaultMaxBodyBytes = 16 * 1024;

    public const int MaxMaxBodyBytes = WriteGuard.MaxMessageBytes;

    [McpServerTool(Name = "peek_messages", Title = "Peek messages", ReadOnly = true, Destructive = false,
        Idempotent = true, OpenWorld = false, UseStructuredContent = true)]
    [Description(
        "Reads messages or dead letters of a queue or subscription on the local Service Bus emulator, with their " +
        "properties, dead-letter reason and description, and body. Never locks, removes or changes a message, and " +
        "never raises a delivery count; works on session-enabled entities without a session. The body comes as " +
        "bodyJson when it is valid JSON (nested at most 48 levels), bodyText when it is UTF-8 text, bodyBase64 otherwise; bodyTruncated is true " +
        "when it was cut at maxBodyBytes (a cut JSON body comes as text). For the next page, call again with " +
        "fromSequenceNumber set to nextSequenceNumber; it is null at the end. This server works on the local " +
        "emulator only. In read-only mode the write tools (resend_dead_letter, dead_letter_message, send_message, purge) are absent.")]
    public async Task<PeekResult> PeekMessagesAsync(
        [Description("Queue name. Give this, or topic and subscription.")]
        string? queue = null,
        [Description("Topic name, together with subscription.")]
        string? topic = null,
        [Description("Subscription name, together with topic.")]
        string? subscription = null,
        [Description("active or dead-letter. Default active.")]
        string? subQueue = null,
        [Description("How many messages, 1 to 100. Default 10.")]
        int? maxCount = null,
        [Description(
            "Start at this sequence number; use nextSequenceNumber from the previous page. Default: the start.")]
        long? fromSequenceNumber = null,
        [Description("Longest body returned, in bytes, 1 to 262144. Default 16384.")]
        int? maxBodyBytes = null,
        CancellationToken cancellationToken = default)
    {
        EntityAddress entity = ToolArguments.Entity(queue, topic, subscription);
        SubQueueKind kind = ToolArguments.SubQueue(subQueue);
        int count = ToolArguments.Range(nameof(maxCount), maxCount, 1, MaxMaxCount, DefaultMaxCount);
        long? from = ToolArguments.SequenceNumber(nameof(fromSequenceNumber), fromSequenceNumber);
        int bodyLimit = ToolArguments.Range(nameof(maxBodyBytes), maxBodyBytes, 1, MaxMaxBodyBytes,
            DefaultMaxBodyBytes);

        // One more than asked tells whether another page follows, and where it starts.
        IReadOnlyList<MessageDetail> page =
            await messages.PeekDetailsAsync(entity, kind, from, count + 1, cancellationToken);
        long? next = page.Count > count ? page[count].SequenceNumber : null;
        List<PeekedMessage> peeked = [.. page.Take(count).Select(detail => PeekedMessage.From(detail, bodyLimit))];

        logger.LogInformation("Tool peek_messages: {Count} messages from {Entity} {SubQueue}", peeked.Count, entity,
            ToolArguments.SubQueueName(kind));
        return new PeekResult(ToolArguments.Describe(entity), ToolArguments.SubQueueName(kind), peeked, next);
    }
}
