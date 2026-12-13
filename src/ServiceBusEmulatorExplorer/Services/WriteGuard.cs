using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using ServiceBusEmulatorExplorer.Configuration;
using ServiceBusEmulatorExplorer.Models;

namespace ServiceBusEmulatorExplorer.Services;

/// <summary>
/// What can be wrong with a dead-letter reason or description.
/// </summary>
public enum DeadLetterTextProblem
{
    ReasonMissing,

    ReasonTooLong,

    DescriptionTooLong
}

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

    InvalidDeadLetterReason,

    InvalidReceiveOptions,

    AlreadyDeadLettered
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

    /// <summary>
    /// Most messages one receive asks for, and most locked messages one page holds.
    /// </summary>
    public const int MaxReceiveCount = 100;

    public static readonly TimeSpan MinReceiveWait = TimeSpan.FromSeconds(1);

    public static readonly TimeSpan MaxReceiveWait = TimeSpan.FromSeconds(60);

    public bool ReadOnly => explorer.Value.ReadOnly;

    public void EnsureWritable()
    {
        if (ReadOnly)
        {
            throw new WriteRefusedException(
                WriteRefusal.ReadOnly,
                "The explorer runs in read-only mode (EXPLORER_READONLY=true); sending, re-sending, dead-lettering, purging and receiving are off.");
        }
    }

    /// <summary>
    /// Purge, re-send, dead-letter and Receive mode receive messages, which a session-enabled entity only allows inside a session.
    /// </summary>
    public async Task EnsureCanReceiveAsync(EntityAddress entity, CancellationToken cancellationToken)
    {
        EnsureWritable();
        if (await entities.GetRequiresSessionAsync(entity, cancellationToken))
        {
            throw SessionRefusal(entity);
        }
    }

    /// <summary>
    /// Read-only mode and the options first, so that neither needs a call to the emulator; then the session rule.
    /// </summary>
    public async Task EnsureCanReceiveAsync(EntityAddress entity, ReceiveOptions options,
        CancellationToken cancellationToken)
    {
        EnsureWritable();
        ValidateReceiveOptions(options);
        await EnsureCanReceiveAsync(entity, cancellationToken);
    }

    /// <summary>
    /// What is wrong with the number and the wait of a receive, as a sentence, or null. <paramref name="held"/>
    /// is the number of locked messages the page already holds.
    /// </summary>
    public static string? ReceiveOptionsError(int maxMessages, TimeSpan maxWait, int held = 0)
    {
        if (maxMessages < 1 || maxMessages > MaxReceiveCount)
        {
            return $"The number of messages must be between 1 and {MaxReceiveCount}.";
        }

        if (maxWait < MinReceiveWait || maxWait > MaxReceiveWait)
        {
            return
                $"The wait must be between {MinReceiveWait.TotalSeconds:0} and {MaxReceiveWait.TotalSeconds:0} seconds.";
        }

        if (held + maxMessages > MaxReceiveCount)
        {
            return held >= MaxReceiveCount
                ? $"{held} locked messages are held, which is the most at a time; complete or abandon some first."
                : $"{held} locked messages are held and at most {MaxReceiveCount} at a time; the number of messages can be at most {MaxReceiveCount - held}.";
        }

        return null;
    }

    /// <summary>
    /// Refuses a receive that <see cref="ReceiveOptionsError"/> finds a problem with.
    /// </summary>
    public static void ValidateReceiveOptions(ReceiveOptions options, int held = 0)
    {
        // Messages that are removed as they are received hold no lock, so the cap on held locks is not theirs.
        int counted = options.Mode == ReceiveKind.PeekLock ? held : 0;
        if (ReceiveOptionsError(options.MaxMessages, options.MaxWait, counted) is { } error)
        {
            throw new WriteRefusedException(WriteRefusal.InvalidReceiveOptions, error);
        }
    }

    private static WriteRefusedException SessionRefusal(EntityAddress entity)
    {
        return new WriteRefusedException(
            WriteRefusal.SessionEntity,
            $"{entity} requires sessions; purge, re-send, dead-letter and receive need a session-aware receive, which the explorer does not do.");
    }

    /// <summary>
    /// Read-only mode and the texts first, so that neither needs a call to the emulator; then the session rule.
    /// Returns the entity's properties, which that rule had to read, so the caller does not read them again.
    /// </summary>
    public async Task<EntityProperties> EnsureCanDeadLetterAsync(EntityAddress entity, string? reason,
        string? description, CancellationToken cancellationToken)
    {
        EnsureWritable();
        ValidateDeadLetterText(reason, description);
        EntityProperties properties = await entities.GetPropertiesAsync(entity, cancellationToken);
        if (properties.RequiresSession == true)
        {
            throw SessionRefusal(entity);
        }

        return properties;
    }

    /// <summary>
    /// What is wrong with a dead-letter reason and description, if anything. The one place that holds the rules.
    /// </summary>
    public static DeadLetterTextProblem? CheckDeadLetterText(string? reason, string? description)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            return DeadLetterTextProblem.ReasonMissing;
        }

        if (reason.Length > MaxDeadLetterTextLength)
        {
            return DeadLetterTextProblem.ReasonTooLong;
        }

        return description is { Length: > MaxDeadLetterTextLength }
            ? DeadLetterTextProblem.DescriptionTooLong
            : null;
    }

    /// <summary>
    /// The problem of <see cref="CheckDeadLetterText"/> as a sentence, or null. It names the field and the limit,
    /// never the value.
    /// </summary>
    public static string? DeadLetterTextError(string? reason, string? description)
    {
        return CheckDeadLetterText(reason, description) switch
        {
            DeadLetterTextProblem.ReasonMissing => "The dead-letter reason is required.",
            DeadLetterTextProblem.ReasonTooLong =>
                $"The dead-letter reason is {reason!.Length} characters; at most {MaxDeadLetterTextLength} are allowed.",
            DeadLetterTextProblem.DescriptionTooLong =>
                $"The dead-letter description is {description!.Length} characters; at most {MaxDeadLetterTextLength} are allowed.",
            _ => null
        };
    }

    /// <summary>
    /// Refuses a dead-letter reason or description that <see cref="CheckDeadLetterText"/> finds a problem with.
    /// </summary>
    public static void ValidateDeadLetterText(string? reason, string? description)
    {
        if (DeadLetterTextError(reason, description) is { } error)
        {
            throw new WriteRefusedException(WriteRefusal.InvalidDeadLetterReason, error);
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
                     message.ContentType, message.Subject, message.MessageId, message.CorrelationId, message.SessionId,
                     message.ReplyTo, message.ReplyToSessionId, message.To
                 })
        {
            size += value is null ? 0 : Encoding.UTF8.GetByteCount(value);
        }

        foreach ((string key, object value) in message.ApplicationProperties)
        {
            size += Encoding.UTF8.GetByteCount(key) + Encoding.UTF8.GetByteCount(PropertyValue.Text(value));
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
