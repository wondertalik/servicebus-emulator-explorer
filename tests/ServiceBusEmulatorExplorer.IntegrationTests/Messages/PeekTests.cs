using Azure.Messaging.ServiceBus;
using Bogus;
using Microsoft.Extensions.DependencyInjection;
using ServiceBusEmulatorExplorer.IntegrationTests.Fixtures;
using ServiceBusEmulatorExplorer.Models;
using ServiceBusEmulatorExplorer.Services;

namespace ServiceBusEmulatorExplorer.IntegrationTests.Messages;

[Collection(EmulatorCollection.Name)]
public sealed class PeekTests(EmulatorFixture fixture, ITestContextAccessor testContextAccessor)
{
    private readonly Faker _faker = new() { Random = new Randomizer(1701) };

    private IMessageService Messages => fixture.Factory.Services.GetRequiredService<IMessageService>();

    [Fact]
    public async Task Peek_pages_30_messages_as_25_then_5_then_none()
    {
        CancellationToken cancellationToken = testContextAccessor.Current.CancellationToken;
        List<ServiceBusMessage> sent = Enumerable.Range(0, 30).Select(_ => Message()).ToList();
        await SendAsync("peek-paging", sent, cancellationToken);
        EntityAddress queue = EntityAddress.ForQueue("peek-paging");

        IReadOnlyList<MessageSummary> first =
            await Messages.PeekAsync(queue, SubQueueKind.Main, null, 25, cancellationToken);
        IReadOnlyList<MessageSummary> second =
            await Messages.PeekAsync(queue, SubQueueKind.Main, first[^1].SequenceNumber + 1, 25, cancellationToken);
        IReadOnlyList<MessageSummary> third =
            await Messages.PeekAsync(queue, SubQueueKind.Main, second[^1].SequenceNumber + 1, 25, cancellationToken);

        first.Count.ShouldBe(25);
        second.Count.ShouldBe(5);
        third.ShouldBeEmpty();
        first.Concat(second).Select(message => message.MessageId).ShouldBe(sent.Select(message => message.MessageId));
        first.Concat(second).Select(message => message.SequenceNumber).ShouldBeInOrder(SortDirection.Ascending);
    }

    [Fact]
    public async Task Peek_returns_the_summary_fields_of_each_message()
    {
        CancellationToken cancellationToken = testContextAccessor.Current.CancellationToken;
        ServiceBusMessage message = Message();
        DateTimeOffset before = DateTimeOffset.UtcNow.AddSeconds(-5);
        await SendAsync("peek-summary", [message], cancellationToken);

        MessageSummary peeked = (await Messages.PeekAsync(
                EntityAddress.ForQueue("peek-summary"), SubQueueKind.Main, null, 100, cancellationToken))
            .Single(item => item.MessageId == message.MessageId);

        peeked.Subject.ShouldBe(message.Subject);
        peeked.BodySize.ShouldBe(message.Body.ToArray().Length);
        peeked.DeliveryCount.ShouldBe(0);
        peeked.State.ShouldBe("Active");
        peeked.EnqueuedTime.ShouldBeGreaterThan(before);
    }

    [Fact]
    public async Task Peek_from_a_sequence_number_starts_at_that_message()
    {
        CancellationToken cancellationToken = testContextAccessor.Current.CancellationToken;
        List<ServiceBusMessage> sent = Enumerable.Range(0, 5).Select(_ => Message()).ToList();
        await SendAsync("peek-sequence", sent, cancellationToken);
        EntityAddress queue = EntityAddress.ForQueue("peek-sequence");
        IReadOnlyList<MessageSummary> all =
            await Messages.PeekAsync(queue, SubQueueKind.Main, null, 100, cancellationToken);
        MessageSummary third = all.Single(message => message.MessageId == sent[2].MessageId);

        IReadOnlyList<MessageSummary> fromThird =
            await Messages.PeekAsync(queue, SubQueueKind.Main, third.SequenceNumber, 100, cancellationToken);

        fromThird[0].MessageId.ShouldBe(sent[2].MessageId);
        fromThird.Select(message => message.MessageId)
            .ShouldBe(all.SkipWhile(message => message != third).Select(message => message.MessageId));
    }

    [Fact]
    public async Task Peek_does_not_change_delivery_count_or_message_counts()
    {
        CancellationToken cancellationToken = testContextAccessor.Current.CancellationToken;
        await SendAsync("peek-state", Enumerable.Range(0, 3).Select(_ => Message()).ToList(), cancellationToken);
        await using (ServiceBusReceiver receiver = fixture.Client.CreateReceiver("peek-state"))
        {
            ServiceBusReceivedMessage locked =
                await receiver.ReceiveMessageAsync(EmulatorFixture.ReceiveWait, cancellationToken);
            await receiver.AbandonMessageAsync(locked, cancellationToken: cancellationToken);
        }

        EntityAddress queue = EntityAddress.ForQueue("peek-state");
        MessageCounts countsBefore = await Messages.CountAsync(queue, cancellationToken);
        IReadOnlyList<MessageSummary> before =
            await Messages.PeekAsync(queue, SubQueueKind.Main, null, 100, cancellationToken);

        for (int i = 0; i < 5; i++)
        {
            await Messages.PeekAsync(queue, SubQueueKind.Main, null, 100, cancellationToken);
            await Messages.CountAsync(queue, cancellationToken);
        }

        IReadOnlyList<MessageSummary> after =
            await Messages.PeekAsync(queue, SubQueueKind.Main, null, 100, cancellationToken);
        (await Messages.CountAsync(queue, cancellationToken)).ShouldBe(countsBefore);
        countsBefore.Active.ShouldBe(new MessageCount(3, false));
        after.ShouldBe(before);
        before.Select(message => message.DeliveryCount).Order().ShouldBe([0, 0, 1]);
    }

    [Fact]
    public async Task Peek_works_on_a_session_queue_without_a_session_and_leaves_it_unchanged()
    {
        CancellationToken cancellationToken = testContextAccessor.Current.CancellationToken;
        await SendAsync(
            "peek-sessions",
            [Message("session-a"), Message("session-b")],
            cancellationToken);
        EntityAddress queue = EntityAddress.ForQueue("peek-sessions");

        IReadOnlyList<MessageSummary> first =
            await Messages.PeekAsync(queue, SubQueueKind.Main, null, 100, cancellationToken);
        IReadOnlyList<MessageSummary> second =
            await Messages.PeekAsync(queue, SubQueueKind.Main, null, 100, cancellationToken);

        first.Count.ShouldBe(2);
        second.ShouldBe(first);
        first.ShouldAllBe(message => message.DeliveryCount == 0);
    }

    private async Task SendAsync(string queue, IReadOnlyList<ServiceBusMessage> messages,
        CancellationToken cancellationToken)
    {
        await using ServiceBusSender sender = fixture.Client.CreateSender(queue);
        await sender.SendMessagesAsync(messages, cancellationToken);
    }

    private ServiceBusMessage Message(string? sessionId = null)
    {
        return new ServiceBusMessage(_faker.Lorem.Paragraph())
        {
            MessageId = _faker.Random.Guid().ToString(),
            Subject = _faker.Commerce.ProductName(),
            SessionId = sessionId
        };
    }
}
