using Azure.Messaging.ServiceBus;
using Bogus;
using Microsoft.Extensions.DependencyInjection;
using ServiceBusEmulatorExplorer.IntegrationTests.Fixtures;
using ServiceBusEmulatorExplorer.Models;
using ServiceBusEmulatorExplorer.Services;

namespace ServiceBusEmulatorExplorer.IntegrationTests.Messages;

/// <summary>
/// Re-send on entities with duplicate detection (window PT20S in the fixture config): a copy that kept the dead
/// letter's message ID would be dropped silently by the broker while the send succeeds.
/// </summary>
[Collection(EmulatorCollection.Name)]
public sealed class ResendDuplicateDetectionTests(EmulatorFixture fixture, ITestContextAccessor testContextAccessor)
{
    /// <summary>
    /// Long enough for the emulator to show a message that was accepted.
    /// </summary>
    private static readonly TimeSpan ArrivalWait = TimeSpan.FromSeconds(10);

    private readonly Faker _faker = new() { Random = new Randomizer(2601) };

    private IMessageService Messages => fixture.Factory.Services.GetRequiredService<IMessageService>();

    [Fact]
    public async Task Emulator_drops_a_second_message_with_the_same_id_inside_the_window()
    {
        CancellationToken cancellationToken = testContextAccessor.Current.CancellationToken;
        EntityAddress queue = EntityAddress.ForQueue("dedup-probe");
        await using ServiceBusSender sender = fixture.Client.CreateSender("dedup-probe");

        await sender.SendMessageAsync(Message("dedup-probe-1"), cancellationToken);
        await sender.SendMessageAsync(Message("dedup-probe-1"), cancellationToken);

        IReadOnlyList<MessageSummary> active = await PeekUntilAsync(queue, SubQueueKind.Main, 2, cancellationToken);
        active.ShouldHaveSingleItem().MessageId.ShouldBe("dedup-probe-1");
    }

    [Fact]
    public async Task Resend_inside_the_window_on_a_duplicate_detection_queue_puts_the_message_back_on_the_queue()
    {
        CancellationToken cancellationToken = testContextAccessor.Current.CancellationToken;
        EntityAddress queue = EntityAddress.ForQueue("resend-dedup");
        ServiceBusMessage original = Message("resend-dedup-1");
        await SendAndDeadLetterAsync("resend-dedup", original, cancellationToken);
        long sequence = (await Messages.PeekAsync(queue, SubQueueKind.DeadLetter, null, 25, cancellationToken))
            .ShouldHaveSingleItem().SequenceNumber;

        ResendResult result = await Messages.ResendDeadLettersAsync(queue, [sequence], cancellationToken);

        result.Resent.ShouldBe(1);
        MessageSummary copy = (await PeekUntilAsync(queue, SubQueueKind.Main, 1, cancellationToken))
            .ShouldHaveSingleItem();
        (await Messages.PeekAsync(queue, SubQueueKind.DeadLetter, null, 25, cancellationToken)).ShouldBeEmpty();

        string newId = result.Outcomes.ShouldHaveSingleItem().NewMessageId.ShouldNotBeNull();
        newId.ShouldNotBe("resend-dedup-1");
        copy.MessageId.ShouldBe(newId);
        MessageDetail detail =
            (await Messages.GetDetailAsync(queue, SubQueueKind.Main, copy.SequenceNumber, cancellationToken))!;
        detail.Body.ToString().ShouldBe(original.Body.ToString());
        detail.ContentType.ShouldBe(original.ContentType);
        detail.Subject.ShouldBe(original.Subject);
        detail.CorrelationId.ShouldBe(original.CorrelationId);
        detail.DeadLetterReason.ShouldBeNull();
        detail.ApplicationProperties.ShouldBe(new Dictionary<string, string>
        {
            ["customer"] = (string) original.ApplicationProperties["customer"],
            ["attempt"] = "1",
            ["OriginalMessageId"] = "resend-dedup-1"
        });
    }

    [Fact]
    public async Task
        Resend_from_a_subscription_of_a_duplicate_detection_topic_reaches_every_subscription_with_a_new_id()
    {
        CancellationToken cancellationToken = testContextAccessor.Current.CancellationToken;
        await using (ServiceBusSender sender = fixture.Client.CreateSender("resend-dedup-topic"))
        {
            await sender.SendMessageAsync(Message("resend-dedup-topic-1"), cancellationToken);
        }

        await using (ServiceBusReceiver receiver = fixture.Client.CreateReceiver("resend-dedup-topic", "dedup-a"))
        {
            ServiceBusReceivedMessage received =
                await receiver.ReceiveMessageAsync(EmulatorFixture.ReceiveWait, cancellationToken);
            await receiver.DeadLetterMessageAsync(received, "test-reason", cancellationToken: cancellationToken);
        }

        EntityAddress subscriptionA = EntityAddress.ForSubscription("resend-dedup-topic", "dedup-a");
        EntityAddress subscriptionB = EntityAddress.ForSubscription("resend-dedup-topic", "dedup-b");
        long sequence = (await Messages.PeekAsync(subscriptionA, SubQueueKind.DeadLetter, null, 25, cancellationToken))
            .ShouldHaveSingleItem().SequenceNumber;

        ResendResult result = await Messages.ResendDeadLettersAsync(subscriptionA, [sequence], cancellationToken);

        string newId = result.Outcomes.ShouldHaveSingleItem().NewMessageId.ShouldNotBeNull();
        (await PeekUntilAsync(subscriptionA, SubQueueKind.Main, 1, cancellationToken))
            .Select(m => m.MessageId).ShouldBe([newId]);
        (await PeekUntilAsync(subscriptionB, SubQueueKind.Main, 2, cancellationToken))
            .Select(m => m.MessageId).ShouldBe(["resend-dedup-topic-1", newId]);
        (await Messages.PeekAsync(subscriptionA, SubQueueKind.DeadLetter, null, 25, cancellationToken)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Resending_a_copy_again_keeps_the_earliest_original_message_id()
    {
        CancellationToken cancellationToken = testContextAccessor.Current.CancellationToken;
        EntityAddress queue = EntityAddress.ForQueue("resend-dedup-twice");
        await SendAndDeadLetterAsync("resend-dedup-twice", Message("resend-dedup-twice-1"), cancellationToken);
        long first = (await Messages.PeekAsync(queue, SubQueueKind.DeadLetter, null, 25, cancellationToken))
            .ShouldHaveSingleItem().SequenceNumber;
        string firstCopyId = (await Messages.ResendDeadLettersAsync(queue, [first], cancellationToken))
            .Outcomes.ShouldHaveSingleItem().NewMessageId.ShouldNotBeNull();
        (await PeekUntilAsync(queue, SubQueueKind.Main, 1, cancellationToken)).ShouldHaveSingleItem();
        await DeadLetterOneAsync("resend-dedup-twice", cancellationToken);
        MessageSummary deadCopy =
            (await Messages.PeekAsync(queue, SubQueueKind.DeadLetter, null, 25, cancellationToken))
            .ShouldHaveSingleItem();
        deadCopy.MessageId.ShouldBe(firstCopyId);

        ResendResult again = await Messages.ResendDeadLettersAsync(queue, [deadCopy.SequenceNumber], cancellationToken);

        string secondCopyId = again.Outcomes.ShouldHaveSingleItem().NewMessageId.ShouldNotBeNull();
        secondCopyId.ShouldNotBe(firstCopyId);
        MessageSummary copy = (await PeekUntilAsync(queue, SubQueueKind.Main, 1, cancellationToken))
            .ShouldHaveSingleItem();
        copy.MessageId.ShouldBe(secondCopyId);
        MessageDetail detail =
            (await Messages.GetDetailAsync(queue, SubQueueKind.Main, copy.SequenceNumber, cancellationToken))!;
        detail.ApplicationProperties["OriginalMessageId"].ShouldBe("resend-dedup-twice-1");
        (await Messages.PeekAsync(queue, SubQueueKind.DeadLetter, null, 25, cancellationToken)).ShouldBeEmpty();
    }

    /// <summary>
    /// Peeks until at least <paramref name="expected"/> messages are there or the arrival wait is over.
    /// </summary>
    private async Task<IReadOnlyList<MessageSummary>> PeekUntilAsync(EntityAddress entity, SubQueueKind subQueue,
        int expected, CancellationToken cancellationToken)
    {
        DateTimeOffset until = DateTimeOffset.UtcNow + ArrivalWait;
        while (true)
        {
            IReadOnlyList<MessageSummary> messages =
                await Messages.PeekAsync(entity, subQueue, null, 25, cancellationToken);
            if (messages.Count >= expected || DateTimeOffset.UtcNow > until)
            {
                return messages;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(500), cancellationToken);
        }
    }

    private async Task SendAndDeadLetterAsync(string queue, ServiceBusMessage message,
        CancellationToken cancellationToken)
    {
        await using (ServiceBusSender sender = fixture.Client.CreateSender(queue))
        {
            await sender.SendMessageAsync(message, cancellationToken);
        }

        await DeadLetterOneAsync(queue, cancellationToken);
    }

    private async Task DeadLetterOneAsync(string queue, CancellationToken cancellationToken)
    {
        await using ServiceBusReceiver receiver = fixture.Client.CreateReceiver(queue);
        ServiceBusReceivedMessage received =
            await receiver.ReceiveMessageAsync(EmulatorFixture.ReceiveWait, cancellationToken);
        await receiver.DeadLetterMessageAsync(received, "validation-failed", "test dead-letter", cancellationToken);
    }

    private ServiceBusMessage Message(string messageId)
    {
        return new ServiceBusMessage($$"""{"id":"{{messageId}}","note":"{{_faker.Lorem.Sentence()}}"}""")
        {
            MessageId = messageId,
            ContentType = "application/json",
            Subject = "order-created",
            CorrelationId = $"{messageId}-correlation",
            ApplicationProperties = { ["customer"] = _faker.Name.LastName(), ["attempt"] = 1 }
        };
    }
}
