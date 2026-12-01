using Azure.Messaging.ServiceBus;
using Bogus;
using Microsoft.Extensions.DependencyInjection;
using ServiceBusEmulatorExplorer.IntegrationTests.Fixtures;
using ServiceBusEmulatorExplorer.Models;
using ServiceBusEmulatorExplorer.Services;

namespace ServiceBusEmulatorExplorer.IntegrationTests.Messages;

[Collection(EmulatorCollection.Name)]
public sealed class DeadLetterPeekTests(EmulatorFixture fixture, ITestContextAccessor testContextAccessor)
{
    private readonly Faker _faker = new() { Random = new Randomizer(1801) };

    private IMessageService Messages => fixture.Factory.Services.GetRequiredService<IMessageService>();

    [Fact]
    public async Task DeadLetter_peek_returns_the_dead_lettered_message_with_its_sequence_number()
    {
        CancellationToken cancellationToken = testContextAccessor.Current.CancellationToken;
        await using ServiceBusSender sender = fixture.Client.CreateSender("dlq-peek");
        await sender.SendMessagesAsync([Message(), Message()], cancellationToken);
        await using ServiceBusReceiver receiver = fixture.Client.CreateReceiver("dlq-peek");
        ServiceBusReceivedMessage received =
            await receiver.ReceiveMessageAsync(EmulatorFixture.ReceiveWait, cancellationToken);
        await receiver.DeadLetterMessageAsync(received, "test-reason", cancellationToken: cancellationToken);

        IReadOnlyList<MessageSummary> deadLettered = await Messages.PeekAsync(
            EntityAddress.ForQueue("dlq-peek"), SubQueueKind.DeadLetter, null, 25, cancellationToken);
        IReadOnlyList<MessageSummary> active = await Messages.PeekAsync(
            EntityAddress.ForQueue("dlq-peek"), SubQueueKind.Main, null, 25, cancellationToken);

        MessageSummary peeked = deadLettered.ShouldHaveSingleItem();
        peeked.MessageId.ShouldBe(received.MessageId);
        peeked.SequenceNumber.ShouldBe(received.SequenceNumber);
        active.ShouldHaveSingleItem().MessageId.ShouldNotBe(received.MessageId);
    }

    [Fact]
    public async Task DeadLetter_subscription_peek_returns_messages_sent_to_the_topic_on_both_tabs()
    {
        CancellationToken cancellationToken = testContextAccessor.Current.CancellationToken;
        ServiceBusMessage kept = Message();
        ServiceBusMessage rejected = Message();
        await using ServiceBusSender sender = fixture.Client.CreateSender("dlq-topic");
        await sender.SendMessagesAsync([rejected, kept], cancellationToken);
        await using ServiceBusReceiver receiver = fixture.Client.CreateReceiver("dlq-topic", "dlq-subscription");
        ServiceBusReceivedMessage received =
            await receiver.ReceiveMessageAsync(EmulatorFixture.ReceiveWait, cancellationToken);
        received.MessageId.ShouldBe(rejected.MessageId);
        await receiver.DeadLetterMessageAsync(received, "test-reason", cancellationToken: cancellationToken);
        EntityAddress subscription = EntityAddress.ForSubscription("dlq-topic", "dlq-subscription");

        IReadOnlyList<MessageSummary> active =
            await Messages.PeekAsync(subscription, SubQueueKind.Main, null, 25, cancellationToken);
        IReadOnlyList<MessageSummary> deadLettered =
            await Messages.PeekAsync(subscription, SubQueueKind.DeadLetter, null, 25, cancellationToken);

        active.ShouldHaveSingleItem().MessageId.ShouldBe(kept.MessageId);
        deadLettered.ShouldHaveSingleItem().MessageId.ShouldBe(rejected.MessageId);
    }

    private ServiceBusMessage Message()
    {
        return new ServiceBusMessage(_faker.Lorem.Sentence()) { MessageId = _faker.Random.Guid().ToString() };
    }
}
