using Azure.Messaging.ServiceBus;
using Bogus;
using Microsoft.Extensions.DependencyInjection;
using ServiceBusEmulatorExplorer.IntegrationTests.Fixtures;
using ServiceBusEmulatorExplorer.Models;
using ServiceBusEmulatorExplorer.Services;

namespace ServiceBusEmulatorExplorer.IntegrationTests.Messages;

[Collection(EmulatorCollection.Name)]
public sealed class ResendTests(EmulatorFixture fixture, ITestContextAccessor testContextAccessor)
{
    private readonly Faker _faker = new() { Random = new Randomizer(2201) };

    private IMessageService Messages => fixture.Factory.Services.GetRequiredService<IMessageService>();

    [Fact]
    public async Task Resend_moves_the_selected_messages_back_intact_and_abandons_the_others()
    {
        CancellationToken cancellationToken = testContextAccessor.Current.CancellationToken;
        EntityAddress queue = EntityAddress.ForQueue("resend-queue");
        List<ServiceBusMessage> sent = Enumerable.Range(1, 5).Select(i => Message($"resend-queue-{i}")).ToList();
        await SendAndDeadLetterAsync("resend-queue", sent, cancellationToken);
        IReadOnlyList<MessageSummary> deadLettered =
            await Messages.PeekAsync(queue, SubQueueKind.DeadLetter, null, 25, cancellationToken);
        deadLettered.Count.ShouldBe(5);
        long[] selected = deadLettered.Where(m => m.MessageId is "resend-queue-2" or "resend-queue-4")
            .Select(m => m.SequenceNumber).ToArray();

        ResendResult result = await Messages.ResendDeadLettersAsync(queue, selected, cancellationToken);

        result.Outcomes.ShouldBe(selected.Select(sequence => new ResendOutcome(sequence, ResendStatus.Resent)));
        IReadOnlyList<MessageSummary> active =
            await Messages.PeekAsync(queue, SubQueueKind.Main, null, 25, cancellationToken);
        active.Select(m => m.MessageId).Order().ShouldBe(["resend-queue-2", "resend-queue-4"]);
        foreach (MessageSummary copy in active)
        {
            MessageDetail detail =
                (await Messages.GetDetailAsync(queue, SubQueueKind.Main, copy.SequenceNumber, cancellationToken))!;
            ServiceBusMessage original = sent.Single(m => m.MessageId == copy.MessageId);
            detail.Body.ToString().ShouldBe(original.Body.ToString());
            detail.Subject.ShouldBe(original.Subject);
            detail.ContentType.ShouldBe(original.ContentType);
            detail.CorrelationId.ShouldBe(original.CorrelationId);
            detail.ApplicationProperties.ShouldBe(new Dictionary<string, string>
            {
                ["customer"] = (string) original.ApplicationProperties["customer"],
                ["attempt"] = "1"
            });
            detail.DeadLetterReason.ShouldBeNull();
        }

        IReadOnlyList<MessageSummary> remaining =
            await Messages.PeekAsync(queue, SubQueueKind.DeadLetter, null, 25, cancellationToken);
        remaining.Select(m => m.MessageId).Order().ShouldBe(["resend-queue-1", "resend-queue-3", "resend-queue-5"]);
        // Azure raises the delivery count of an abandoned message by one; emulator 2.0.1 does not count abandons in
        // the dead-letter sub-queue (its peek keeps showing 0). Either way the message stays dead-lettered, intact.
        foreach (MessageSummary message in remaining)
        {
            int before = deadLettered.Single(m => m.SequenceNumber == message.SequenceNumber).DeliveryCount;
            message.DeliveryCount.ShouldBeOneOf(before, before + 1);
            message.BodySize.ShouldBe(deadLettered.Single(m => m.SequenceNumber == message.SequenceNumber).BodySize);
        }
    }

    [Fact]
    public async Task Resend_reports_a_sequence_number_that_is_not_in_the_dead_letter_queue_as_not_found()
    {
        CancellationToken cancellationToken = testContextAccessor.Current.CancellationToken;
        EntityAddress queue = EntityAddress.ForQueue("resend-missing");
        await SendAndDeadLetterAsync("resend-missing", [Message("resend-missing-1")], cancellationToken);

        ResendResult result = await Messages.ResendDeadLettersAsync(queue, [987_654_321], cancellationToken);

        result.Outcomes.ShouldBe([new ResendOutcome(987_654_321, ResendStatus.NotFound)]);
        (await Messages.PeekAsync(queue, SubQueueKind.Main, null, 25, cancellationToken)).ShouldBeEmpty();
        (await Messages.PeekAsync(queue, SubQueueKind.DeadLetter, null, 25, cancellationToken))
            .ShouldHaveSingleItem().MessageId.ShouldBe("resend-missing-1");
    }

    [Fact]
    public async Task Resend_from_a_subscription_sends_the_copy_to_the_topic_so_every_subscription_gets_it()
    {
        CancellationToken cancellationToken = testContextAccessor.Current.CancellationToken;
        await using (ServiceBusSender sender = fixture.Client.CreateSender("resend-topic"))
        {
            await sender.SendMessageAsync(Message("resend-topic-1"), cancellationToken);
        }

        await using (ServiceBusReceiver receiver = fixture.Client.CreateReceiver("resend-topic", "resend-a"))
        {
            ServiceBusReceivedMessage received =
                await receiver.ReceiveMessageAsync(EmulatorFixture.ReceiveWait, cancellationToken);
            await receiver.DeadLetterMessageAsync(received, "test-reason", cancellationToken: cancellationToken);
        }

        EntityAddress subscriptionA = EntityAddress.ForSubscription("resend-topic", "resend-a");
        long sequence = (await Messages.PeekAsync(subscriptionA, SubQueueKind.DeadLetter, null, 25, cancellationToken))
            .ShouldHaveSingleItem().SequenceNumber;

        ResendResult result = await Messages.ResendDeadLettersAsync(subscriptionA, [sequence], cancellationToken);

        result.Resent.ShouldBe(1);
        (await Messages.PeekAsync(subscriptionA, SubQueueKind.Main, null, 25, cancellationToken))
            .Select(m => m.MessageId).ShouldBe(["resend-topic-1"]);
        (await Messages.PeekAsync(subscriptionA, SubQueueKind.DeadLetter, null, 25, cancellationToken)).ShouldBeEmpty();
        (await Messages.PeekAsync(EntityAddress.ForSubscription("resend-topic", "resend-b"), SubQueueKind.Main, null,
                25, cancellationToken))
            .Select(m => m.MessageId).ShouldBe(["resend-topic-1", "resend-topic-1"]);
    }

    [Fact]
    public async Task Resend_is_refused_on_a_session_queue()
    {
        CancellationToken cancellationToken = testContextAccessor.Current.CancellationToken;

        WriteRefusedException refused = await Should.ThrowAsync<WriteRefusedException>(() =>
            Messages.ResendDeadLettersAsync(EntityAddress.ForQueue("resend-sessions"), [1], cancellationToken));

        refused.Reason.ShouldBe(WriteRefusal.SessionEntity);
    }

    private async Task SendAndDeadLetterAsync(string queue, IReadOnlyList<ServiceBusMessage> messages,
        CancellationToken cancellationToken)
    {
        await using ServiceBusSender sender = fixture.Client.CreateSender(queue);
        await sender.SendMessagesAsync(messages, cancellationToken);
        await using ServiceBusReceiver receiver = fixture.Client.CreateReceiver(queue);
        for (int i = 0; i < messages.Count; i++)
        {
            ServiceBusReceivedMessage received =
                await receiver.ReceiveMessageAsync(EmulatorFixture.ReceiveWait, cancellationToken);
            await receiver.DeadLetterMessageAsync(received, "validation-failed", "test dead-letter", cancellationToken);
        }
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
