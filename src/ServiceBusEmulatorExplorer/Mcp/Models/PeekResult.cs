using System.Text.Json;
using ServiceBusEmulatorExplorer.Models;

namespace ServiceBusEmulatorExplorer.Mcp.Models;

/// <summary>
/// Result of <c>peek_messages</c>: one page, and where the next page starts (null at the end).
/// </summary>
public sealed record PeekResult(
    string Entity,
    string SubQueue,
    IReadOnlyList<PeekedMessage> Messages,
    long? NextSequenceNumber);

/// <summary>
/// One peeked message. Exactly one of <see cref="BodyJson"/>, <see cref="BodyText"/> and <see cref="BodyBase64"/> is
/// set; <see cref="BodyBytes"/> is the full size and <see cref="BodyTruncated"/> says the body was cut.
/// </summary>
public sealed record PeekedMessage(
    long SequenceNumber,
    string MessageId,
    string State,
    DateTimeOffset EnqueuedTime,
    int DeliveryCount,
    string? ContentType,
    string? Subject,
    string? CorrelationId,
    string? SessionId,
    TimeSpan TimeToLive,
    IReadOnlyDictionary<string, string> ApplicationProperties,
    string? DeadLetterReason,
    string? DeadLetterErrorDescription,
    string? DeadLetterSource,
    JsonElement? BodyJson,
    string? BodyText,
    string? BodyBase64,
    int BodyBytes,
    bool BodyTruncated)
{
    public static PeekedMessage From(MessageDetail detail, int maxBodyBytes)
    {
        MessageBodyForm body = MessageBody.Describe(detail.Body.ToMemory(), maxBodyBytes);
        return new PeekedMessage(
            detail.SequenceNumber,
            detail.MessageId,
            detail.State,
            detail.EnqueuedTime,
            detail.DeliveryCount,
            detail.ContentType,
            detail.Subject,
            detail.CorrelationId,
            detail.SessionId,
            detail.TimeToLive,
            detail.ApplicationProperties,
            detail.DeadLetterReason,
            detail.DeadLetterErrorDescription,
            detail.DeadLetterSource,
            body.Json,
            body.Text,
            body.Base64,
            body.Bytes,
            body.Truncated);
    }
}
