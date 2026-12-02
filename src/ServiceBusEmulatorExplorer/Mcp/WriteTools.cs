using System.ComponentModel;
using System.Reflection;
using System.Text.Json;
using ModelContextProtocol.Server;
using ServiceBusEmulatorExplorer.Mcp.Models;
using ServiceBusEmulatorExplorer.Models;
using ServiceBusEmulatorExplorer.Services;

namespace ServiceBusEmulatorExplorer.Mcp;

/// <summary>
/// The tools that change data. They exist only when the explorer is not in read-only mode, and every write still
/// passes <see cref="WriteGuard"/> in the service.
/// </summary>
[McpServerToolType]
public sealed class WriteTools(IMessageService messages, ILogger<WriteTools> logger)
{
    /// <summary>
    /// Names of the tools in this class, from their attributes.
    /// </summary>
    public static IReadOnlyList<string> Names { get; } =
    [
        .. typeof(WriteTools).GetMethods()
            .Select(method => method.GetCustomAttribute<McpServerToolAttribute>()?.Name)
            .OfType<string>()
    ];

    [McpServerTool(Name = "send_message", Title = "Send a message", ReadOnly = false, Destructive = false,
        Idempotent = false, OpenWorld = false, UseStructuredContent = true)]
    [Description(
        "Sends one message to a queue or topic on the local Service Bus emulator. A message sent to a topic reaches " +
        "every subscription whose rules match. Checked before sending, as in the explorer's UI: at most 256 KB, a " +
        "time to live of at most 1 hour, a valid JSON body when the content type is JSON, and a session ID for a " +
        "session-enabled queue. Returns the message ID (generated when not given), and the sequence number of a " +
        "scheduled message. Calling it twice sends two messages. This server works on the local emulator only.")]
    public async Task<SendResult> SendMessageAsync(
        [Description("Queue name. Give this or topic.")]
        string? queue = null,
        [Description("Topic name. Give this or queue.")]
        string? topic = null,
        [Description("The message body as text. Required.")]
        string? body = null,
        [Description("Content type. Default application/json, which requires a valid JSON body.")]
        string? contentType = null,
        [Description("Subject (label).")] string? subject = null,
        [Description("Message ID. Default: a new GUID.")]
        string? messageId = null,
        [Description("Correlation ID.")] string? correlationId = null,
        [Description("Session ID; required by a session-enabled queue.")]
        string? sessionId = null,
        [Description("Application properties: names with string values (numbers and booleans are sent as text).")]
        IReadOnlyDictionary<string, JsonElement>? applicationProperties = null,
        [Description("Time to live in seconds, at most 3600. Default: the entity's.")]
        int? timeToLiveSeconds = null,
        [Description("Schedule the message for this time: ISO 8601 with Z or an offset, for example " +
                     "2026-12-02T10:30:00Z or 2026-12-02T11:30:00+01:00. Other notations are refused.")]
        string? scheduledEnqueueTimeUtc = null,
        CancellationToken cancellationToken = default)
    {
        SendTarget target = ToolArguments.Target(queue, topic);
        OutgoingMessage message = new()
        {
            Body = ToolArguments.Required(nameof(body), body, "the message body as text."),
            ContentType = contentType ?? OutgoingMessage.DefaultContentType,
            Subject = subject,
            MessageId = messageId,
            CorrelationId = correlationId,
            SessionId = sessionId,
            ApplicationProperties = ToolArguments.Properties(nameof(applicationProperties), applicationProperties),
            TimeToLive = timeToLiveSeconds is { } seconds ? TimeSpan.FromSeconds(seconds) : null,
            ScheduledEnqueueTime = ToolArguments.UtcTime(nameof(scheduledEnqueueTimeUtc), scheduledEnqueueTimeUtc)
        };

        SentMessage sent = await messages.SendAsync(target, message, cancellationToken);
        logger.LogInformation("Tool send_message: sent to {Target}, scheduled {Scheduled}", target,
            message.ScheduledEnqueueTime is not null);
        return new SendResult(target.ToString(), sent.MessageId, sent.SequenceNumber, message.ScheduledEnqueueTime);
    }

    [McpServerTool(Name = "resend_dead_letter", Title = "Re-send dead letters", ReadOnly = false,
        Destructive = false, Idempotent = false, OpenWorld = false, UseStructuredContent = true)]
    [Description(
        "Re-sends dead-lettered messages of a queue or subscription on the local Service Bus emulator and removes " +
        "them from the dead-letter queue. Select with exactly one of: messageId, sequenceNumber, or bodyField with " +
        "bodyValue (a dot-separated path into a JSON body, such as order.id, compared as text). When several dead " +
        "letters match, nothing is re-sent unless allMatches is true; the result lists the matching sequence " +
        "numbers. No match returns notFound with the number of dead letters examined. An outcome with status " +
        "notFound means the dead letter is no longer there; notProcessed means it was not handled (the outcome's " +
        "error says why) and the call can be repeated. Each copy keeps the body and " +
        "properties without the dead-letter reason; it is sent first and the dead letter is removed only after the " +
        "send succeeded. newMessageId left out (automatic): the copy gets a new message ID when the target has " +
        "duplicate detection, and keeps it otherwise; true: always a new ID; false: keep the ID, and on a queue with " +
        "duplicate detection the dead letter is removed only after the copy was seen on the queue. A copy not " +
        "seen within 10 seconds leaves the dead letter in place (status droppedAsDuplicate): either the broker " +
        "dropped it as a duplicate or a consumer already received it, so check before re-sending with " +
        "newMessageId true. false on a topic with duplicate detection is refused. A new ID keeps the original in " +
        "the property OriginalMessageId. From a " +
        "subscription the copy goes to the topic, so every " +
        "subscription whose rules match receives it. Refused on session-enabled entities. Calling it again re-sends " +
        "again. This server works on the local emulator only.")]
    public async Task<ResendToolResult> ResendDeadLetterAsync(
        [Description("Queue name. Give this, or topic and subscription.")]
        string? queue = null,
        [Description("Topic name, together with subscription.")]
        string? topic = null,
        [Description("Subscription name, together with topic.")]
        string? subscription = null,
        [Description("Select the dead letter with this message ID.")]
        string? messageId = null,
        [Description("Select the dead letter with this sequence number.")]
        long? sequenceNumber = null,
        [Description("Dot-separated path into the JSON body, such as order.id; give bodyValue too.")]
        string? bodyField = null,
        [Description("The value bodyField must have, compared as text (numbers and booleans as written in JSON). " +
                     "The text null matches a JSON null as well as the string \"null\".")]
        string? bodyValue = null,
        [Description("Re-send every match when several dead letters match. Default false.")]
        bool allMatches = false,
        [Description("Leave out for automatic (a new ID only where the target has duplicate detection); true for " +
                     "always a new ID; false to keep the ID.")]
        bool? newMessageId = null,
        CancellationToken cancellationToken = default)
    {
        EntityAddress entity = ToolArguments.Entity(queue, topic, subscription);
        DeadLetterSelector selector = ToolArguments.Selector(messageId, sequenceNumber, bodyField, bodyValue);
        MessageIdMode mode = newMessageId switch
        {
            null => MessageIdMode.Automatic,
            true => MessageIdMode.New,
            false => MessageIdMode.Keep
        };

        ResendSelection selection =
            await messages.ResendDeadLettersAsync(entity, selector, allMatches, mode, cancellationToken);
        ResendResult result = selection.Result;
        string? note = selection.Matches.Count switch
        {
            0 => $"No dead letter matches; {selection.Scanned} were examined. Nothing was re-sent.",
            > 1 when !allMatches => $"{selection.Matches.Count} dead letters match; nothing was re-sent. Call again " +
                                    "with allMatches true to re-send all of them, or select one by sequenceNumber.",
            _ when result.Cancelled => "The re-send was stopped; the remaining dead letters were not processed.",
            _ when result.Error is { } error =>
                $"The re-send stopped on an error ({error}). The outcomes say what was done; the dead letters with " +
                "status notProcessed were not sent. Call again to re-send them.",
            _ when result.Outcomes.Count(outcome => outcome.Status == ResendStatus.NotProcessed) is > 0 and var left =>
                $"{left} selected dead {(left == 1 ? "letter was" : "letters were")} not processed (status " +
                "notProcessed); each outcome's error says why. Call again to re-send.",
            _ => null
        };
        logger.LogInformation(
            "Tool resend_dead_letter: by {Selector} on {Entity}, {Matches} matched, {Resent} re-sent, ids {Mode}",
            selector.Kind, entity, selection.Matches.Count, result.Resent, mode);
        return new ResendToolResult(
            ToolArguments.Describe(entity),
            ToolArguments.ResendTarget(entity),
            result.Resent,
            selection.Matches.Count == 0,
            selection.Scanned,
            selection.Matches,
            ResendToolResult.MessageIdModeName(mode),
            selection.NewMessageIds,
            note,
            [.. result.Outcomes.Select(outcome => ResendToolOutcome.From(outcome, selection.MessageIds))]);
    }

    [McpServerTool(Name = "purge", Title = "Purge a queue, subscription or dead-letter queue", ReadOnly = false,
        Destructive = true, Idempotent = true, OpenWorld = false, UseStructuredContent = true)]
    [Description(
        "Removes every message that can be received from one sub-queue of a queue or subscription on the local " +
        "Service Bus emulator: subQueue active, or dead-letter. The other sub-queue is not touched. Scheduled and " +
        "deferred messages stay. The removed messages are gone; there is no undo. Returns the number removed and " +
        "whether the purge was complete; when the emulator stops handing out messages that a peek still finds, " +
        "complete is false and calling purge again removes the rest; complete is also false when the call was " +
        "stopped or stopped on an error after removing some (note says which). Refused on session-enabled entities. This " +
        "server works on the local emulator only.")]
    public async Task<PurgeToolResult> PurgeAsync(
        [Description("Queue name. Give this, or topic and subscription.")]
        string? queue = null,
        [Description("Topic name, together with subscription.")]
        string? topic = null,
        [Description("Subscription name, together with topic.")]
        string? subscription = null,
        [Description("active or dead-letter. Required: purge never picks one for you.")]
        string? subQueue = null,
        CancellationToken cancellationToken = default)
    {
        EntityAddress entity = ToolArguments.Entity(queue, topic, subscription);
        SubQueueKind kind = ToolArguments.SubQueue(ToolArguments.Required(nameof(subQueue), subQueue,
            "active or dead-letter; purge never picks one for you."));

        PurgeResult result = await messages.PurgeAsync(entity, kind, cancellationToken);
        logger.LogInformation("Tool purge: removed {Removed} from {Entity} {SubQueue}, complete {Complete}",
            result.Removed, entity, ToolArguments.SubQueueName(kind),
            result is { Cancelled: false, Incomplete: false, Error: null });
        string? note = result switch
        {
            { Error: { } error } => $"The purge stopped on an error after removing {result.Removed} ({error}). Call " +
                                    "purge again to remove the rest.",
            { Cancelled: true } => "The purge was stopped; messages it had received but not removed come back " +
                                   "once their lock is released or expires.",
            { Incomplete: true } => "The emulator stopped handing out messages that a peek still finds. Call purge " +
                                    "again to remove the rest.",
            _ => null
        };
        return new PurgeToolResult(ToolArguments.Describe(entity), ToolArguments.SubQueueName(kind), result.Removed,
            result is { Cancelled: false, Incomplete: false, Error: null }, note);
    }
}
