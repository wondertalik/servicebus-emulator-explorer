using Azure.Messaging.ServiceBus;
using Microsoft.Extensions.DependencyInjection;
using ServiceBusEmulatorExplorer.IntegrationTests.Fixtures;
using ServiceBusEmulatorExplorer.Models;
using ServiceBusEmulatorExplorer.Services;

namespace ServiceBusEmulatorExplorer.IntegrationTests.Messages;

/// <summary>
/// The tests of this class run one after another and share one queue with the dead-letter action's tests; each
/// starts by emptying it.
/// </summary>
[Collection(EmulatorCollection.Name)]
public sealed class ReceiveModeTests(EmulatorFixture fixture, ITestContextAccessor testContextAccessor)
{
    private const string QueueName = "dead-letter-action";

    private static readonly EntityAddress Queue = EntityAddress.ForQueue(QueueName);

    private static readonly TimeSpan ShortWait = TimeSpan.FromSeconds(3);

    private IMessageService Messages => fixture.Factory.Services.GetRequiredService<IMessageService>();

    private CancellationToken CancellationToken => testContextAccessor.Current.CancellationToken;

    [Fact]
    public async Task Emulator_removes_exactly_the_messages_a_receive_and_delete_returns()
    {
        await SeedAsync("rad-1", "rad-2", "rad-3", "rad-4", "rad-5");
        await using ServiceBusReceiver receiver = fixture.Client.CreateReceiver(QueueName,
            new ServiceBusReceiverOptions { ReceiveMode = ServiceBusReceiveMode.ReceiveAndDelete });

        IReadOnlyList<ServiceBusReceivedMessage> received =
            await receiver.ReceiveMessagesAsync(3, EmulatorFixture.ReceiveWait, CancellationToken);

        received.Select(message => message.MessageId).ShouldBe(["rad-1", "rad-2", "rad-3"]);
        (await ActiveAsync()).Select(message => message.MessageId).ShouldBe(["rad-4", "rad-5"]);
    }

    [Fact]
    public async Task Emulator_counts_a_delivery_when_a_locked_message_is_abandoned()
    {
        await SeedAsync("count-1");
        await using ServiceBusReceiver receiver = fixture.Client.CreateReceiver(QueueName);

        ServiceBusReceivedMessage first =
            await receiver.ReceiveMessageAsync(EmulatorFixture.ReceiveWait, CancellationToken);
        int peekedWhileLocked = (await ActiveAsync()).ShouldHaveSingleItem().DeliveryCount;
        await receiver.AbandonMessageAsync(first, cancellationToken: CancellationToken);
        int peekedAfterAbandon = (await ActiveAsync()).ShouldHaveSingleItem().DeliveryCount;
        ServiceBusReceivedMessage second =
            await receiver.ReceiveMessageAsync(EmulatorFixture.ReceiveWait, CancellationToken);
        await receiver.CompleteMessageAsync(second, CancellationToken);

        (first.DeliveryCount, peekedWhileLocked, peekedAfterAbandon, second.DeliveryCount).ShouldBe((1, 0, 1, 2));
    }

    [Fact]
    public async Task Emulator_keeps_a_locked_message_from_other_receivers_and_still_shows_it_to_a_peek()
    {
        await SeedAsync("held-1");
        await using ServiceBusReceiver holder = fixture.Client.CreateReceiver(QueueName);
        await using ServiceBusReceiver other = fixture.Client.CreateReceiver(QueueName);

        ServiceBusReceivedMessage held =
            await holder.ReceiveMessageAsync(EmulatorFixture.ReceiveWait, CancellationToken);
        ServiceBusReceivedMessage? second = await other.ReceiveMessageAsync(ShortWait, CancellationToken);
        MessageSummary peeked = (await ActiveAsync()).ShouldHaveSingleItem();
        await holder.CompleteMessageAsync(held, CancellationToken);

        second.ShouldBeNull();
        peeked.MessageId.ShouldBe("held-1");
        (held.LockedUntil - DateTimeOffset.UtcNow).ShouldBeGreaterThan(TimeSpan.FromSeconds(30));
    }

    /// <summary>
    /// Empties the queue, sends one message per ID and returns their sequence numbers in that order.
    /// </summary>
    private async Task<long[]> SeedAsync(params string[] messageIds)
    {
        await Messages.PurgeAsync(Queue, SubQueueKind.Main, CancellationToken);
        await Messages.PurgeAsync(Queue, SubQueueKind.DeadLetter, CancellationToken);
        await using ServiceBusSender sender = fixture.Client.CreateSender(QueueName);
        foreach (string messageId in messageIds)
        {
            await sender.SendMessageAsync(new ServiceBusMessage("{}") { MessageId = messageId }, CancellationToken);
        }

        IReadOnlyList<MessageSummary> active = await ActiveAsync();
        active.Select(message => message.MessageId).ShouldBe(messageIds);
        return [.. active.Select(message => message.SequenceNumber)];
    }

    private async Task<IReadOnlyList<MessageSummary>> ActiveAsync()
    {
        return
        [
            .. (await Messages.PeekAsync(Queue, SubQueueKind.Main, null, 100, CancellationToken))
            .Where(message => message.State == "Active")
        ];
    }
}
