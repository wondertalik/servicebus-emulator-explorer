using ServiceBusEmulatorExplorer.Models;
using ServiceBusEmulatorExplorer.Services;

namespace ServiceBusEmulatorExplorer.UnitTests.Services;

public sealed class ActionTextTests
{
    [Theory]
    [InlineData(0, "0 messages")]
    [InlineData(1, "1 message")]
    [InlineData(2, "2 messages")]
    public void Plural_says_message_for_one_and_messages_otherwise(long count, string text)
    {
        ActionText.Plural(count).ShouldBe(text);
    }

    [Theory]
    [InlineData(ResendStatus.Resent, null, null, "re-sent")]
    [InlineData(ResendStatus.Resent, null, "ord-2", "re-sent as ord-2")]
    [InlineData(ResendStatus.ResentOriginalKept, "lock lost", "ord-2",
        "re-sent as ord-2, but the dead-lettered original could not be removed; it is now on the entity and still in the dead-letter queue (lock lost)")]
    [InlineData(ResendStatus.NotFound, null, null, "not found in the dead-letter queue; nothing changed")]
    [InlineData(ResendStatus.NotProcessed, "the entity is gone", null, "not processed: the entity is gone")]
    [InlineData(ResendStatus.NotProcessed, null, null,
        "not processed: the re-send was stopped first; it stays dead-lettered")]
    [InlineData(ResendStatus.Failed, "timeout", null, "failed, it stays dead-lettered (timeout)")]
    [InlineData(ResendStatus.DroppedAsDuplicate, "not seen on the queue", null,
        "failed, it stays dead-lettered (not seen on the queue)")]
    public void A_re_send_is_described_by_what_happened_to_the_message(ResendStatus status, string? error,
        string? newMessageId, string text)
    {
        ActionText.Describe(new ResendOutcome(7, status, error, newMessageId)).ShouldBe(text);
    }

    [Theory]
    [InlineData(DeadLetterStatus.DeadLettered, null, "dead-lettered")]
    [InlineData(DeadLetterStatus.NotFound, null, "not found in the queue; nothing changed")]
    [InlineData(DeadLetterStatus.NotProcessed, "another message is in front",
        "not processed: another message is in front")]
    [InlineData(DeadLetterStatus.NotProcessed, null, "not processed: the action was stopped first; it stays active")]
    [InlineData(DeadLetterStatus.Failed, "timeout", "failed: timeout")]
    public void A_dead_lettering_is_described_by_what_happened_to_the_message(DeadLetterStatus status, string? error,
        string text)
    {
        ActionText.Describe(new DeadLetterOutcome(7, status, error)).ShouldBe(text);
    }
}
