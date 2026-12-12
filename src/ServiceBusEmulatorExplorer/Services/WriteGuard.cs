using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using ServiceBusEmulatorExplorer.Configuration;
using ServiceBusEmulatorExplorer.Models;

namespace ServiceBusEmulatorExplorer.Services;

public enum WriteRefusal
{
    ReadOnly,

    SessionEntity,

    SessionIdRequired,

    TooLarge,

    InvalidTimeToLive,

    InvalidJson,

    DuplicateDetectionUnknown,

    KeptIdNotVerifiable,

    NotAtFront,

    NotReceivable,

    InvalidDeadLetterReason
}

/// <summary>
/// A write the explorer refused before calling the broker.
/// </summary>
public sealed class WriteRefusedException(WriteRefusal reason, string message) : InvalidOperationException(message)
{
    public WriteRefusal Reason { get; } = reason;
}

/// <summary>
/// The one place every write passes first: read-only mode, session rules and the emulator's message limits.
/// </summary>
public sealed class WriteGuard(IOptions<ExplorerOptions> explorer, IEntityService entities)
{
    /// <summary>
    /// The emulator's message size limit; not configurable on the emulator.
    /// </summary>
    public const int MaxMessageBytes = 256 * 1024;

    /// <summary>
    /// The emulator's longest time to live.
    /// </summary>
    public static readonly TimeSpan MaxTimeToLive = TimeSpan.FromHours(1);

    /// <summary>
    /// The reason a message gets when none is given.
    /// </summary>
    public const string DefaultDeadLetterReason = "DeadLetteredByExplorer";

    /// <summary>
    /// Longest dead-letter reason and description, in characters: the limit of the Service Bus SDK for both.
    /// </summary>
    public const int MaxDeadLetterTextLength = 4096;

    public bool ReadOnly => explorer.Value.ReadOnly;

    public void EnsureWritable()
    {
        if (ReadOnly)
        {
            throw new WriteRefusedException(
                WriteRefusal.ReadOnly,
                "The explorer runs in read-only mode (EXPLORER_READONLY=true); sending, re-sending, dead-lettering and purging are off.");
        }
    }

    /// <summary>
    /// Purge, re-send and dead-letter receive messages, which a session-enabled entity only allows inside a session.
    /// </summary>
    public async Task EnsureCanReceiveAsync(EntityAddress entity, CancellationToken cancellationToken)
    {
        EnsureWritable();
        if (await entities.GetRequiresSessionAsync(entity, cancellationToken))
        {
            throw new WriteRefusedException(
                WriteRefusal.SessionEntity,
                $"{entity} requires sessions; purge, re-send and dead-letter need a session-aware receive, which the explorer does not do.");
        }
    }

    /// <summary>
    /// Read-only mode and the texts first, so that neither needs a call to the emulator; then the session rule.
    /// </summary>
    public async Task EnsureCanDeadLetterAsync(EntityAddress entity, string? reason, string? description,
        CancellationToken cancellationToken)
    {
        EnsureWritable();
        ValidateDeadLetterText(reason, description);
        await EnsureCanReceiveAsync(entity, cancellationToken);
    }

    /// <summary>
    /// Checks a dead-letter reason and description. The refusal names the field and the limit, never the value.
    /// </summary>
    public static void ValidateDeadLetterText(string? reason, string? description)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            throw new WriteRefusedException(
                WriteRefusal.InvalidDeadLetterReason,
                "The dead-letter reason is required.");
        }

        if (reason.Length > MaxDeadLetterTextLength)
        {
            throw new WriteRefusedException(
                WriteRefusal.InvalidDeadLetterReason,
                $"The dead-letter reason is {reason.Length} characters; at most {MaxDeadLetterTextLength} are allowed.");
        }

        if (description is { Length: > MaxDeadLetterTextLength })
        {
            throw new WriteRefusedException(
                WriteRefusal.InvalidDeadLetterReason,
                $"The dead-letter description is {description.Length} characters; at most {MaxDeadLetterTextLength} are allowed.");
        }
    }

    public async Task EnsureCanSendAsync(SendTarget target, OutgoingMessage message,
        CancellationToken cancellationToken)
    {
        EnsureWritable();
        Validate(message);
        if (!target.IsTopic
            && string.IsNullOrWhiteSpace(message.SessionId)
            && await entities.GetRequiresSessionAsync(EntityAddress.ForQueue(target.Name), cancellationToken))
        {
            throw new WriteRefusedException(
                WriteRefusal.SessionIdRequired,
                $"Queue {target.Name} requires sessions; set a session ID.");
        }
    }

    /// <summary>
    /// Checks the message on its own, without calling the broker.
    /// </summary>
    public static void Validate(OutgoingMessage message)
    {
        int size = EncodedSize(message);
        if (size > MaxMessageBytes)
        {
            throw new WriteRefusedException(
                WriteRefusal.TooLarge,
                string.Create(CultureInfo.InvariantCulture,
                    $"The message is {size:N0} bytes; the emulator accepts at most {MaxMessageBytes:N0} bytes (256 KB)."));
        }

        if (message.TimeToLive is { } timeToLive && (timeToLive <= TimeSpan.Zero || timeToLive > MaxTimeToLive))
        {
            throw new WriteRefusedException(
                WriteRefusal.InvalidTimeToLive,
                "The time to live must be more than 0 and at most 1 hour on the emulator.");
        }

        if (IsJson(message.ContentType))
        {
            try
            {
                using JsonDocument _ = JsonDocument.Parse(message.Body);
            }
            catch (JsonException exception)
            {
                // Position only: the parser's own message can quote the body.
                throw new WriteRefusedException(
                    WriteRefusal.InvalidJson,
                    $"The body is not valid JSON (line {exception.LineNumber + 1}, byte {exception.BytePositionInLine + 1}). Fix it or change the content type.");
            }
        }
    }

    /// <summary>
    /// Bytes of the body and the properties as UTF-8: the part of the message the 256 KB limit is about.
    /// </summary>
    public static int EncodedSize(OutgoingMessage message)
    {
        int size = Encoding.UTF8.GetByteCount(message.Body);
        foreach (string? value in new[]
                 {
                     message.ContentType, message.Subject, message.MessageId, message.CorrelationId, message.SessionId
                 })
        {
            size += value is null ? 0 : Encoding.UTF8.GetByteCount(value);
        }

        foreach ((string key, string value) in message.ApplicationProperties)
        {
            size += Encoding.UTF8.GetByteCount(key) + Encoding.UTF8.GetByteCount(value);
        }

        return size;
    }

    public static bool IsJson(string? contentType)
    {
        if (string.IsNullOrWhiteSpace(contentType))
        {
            return false;
        }

        string mediaType = contentType.Split(';', 2)[0].Trim();
        return mediaType.Equals("application/json", StringComparison.OrdinalIgnoreCase)
               || mediaType.EndsWith("+json", StringComparison.OrdinalIgnoreCase);
    }
}
