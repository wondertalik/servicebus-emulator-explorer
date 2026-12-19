using Azure.Messaging.ServiceBus;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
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

        // One receive returns what the emulator has ready, which can be fewer than asked for.
        List<ServiceBusReceivedMessage> received = [];
        while (received.Count < 3)
        {
            IReadOnlyList<ServiceBusReceivedMessage> batch = await receiver.ReceiveMessagesAsync(
                3 - received.Count, EmulatorFixture.ReceiveWait, CancellationToken);
            batch.ShouldNotBeEmpty("the emulator handed out no message within the wait");
            received.AddRange(batch);
        }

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

    [Fact]
    public async Task Complete_removes_the_held_message_and_leaves_the_others()
    {
        long[] sequences = await SeedAsync("complete-1", "complete-2", "complete-3");
        await using IReceivedBatch batch = await Messages.ReceiveAsync(Queue, SubQueueKind.Main, Next(1),
            CancellationToken);
        ReceivedMessage held = batch.Messages.ShouldHaveSingleItem();

        IReadOnlyList<SettleOutcome> outcomes = await batch.CompleteAsync([held.SequenceNumber], CancellationToken);

        (held.SequenceNumber, held.Status, held.Detail.MessageId)
            .ShouldBe((sequences[0], ReceivedStatus.Locked, "complete-1"));
        held.LockedUntil.ShouldNotBeNull().ShouldBeGreaterThan(DateTimeOffset.UtcNow.AddSeconds(30));
        outcomes.ShouldBe([new SettleOutcome(sequences[0], ReceivedStatus.Completed)]);
        IReadOnlyList<MessageSummary> active = await ActiveAsync();
        active.Select(message => message.MessageId).ShouldBe(["complete-2", "complete-3"]);
        active.ShouldAllBe(message => message.DeliveryCount == 0);
    }

    [Fact]
    public async Task Abandon_makes_the_message_receivable_again_at_once()
    {
        long sequence = (await SeedAsync("abandon-1")).ShouldHaveSingleItem();
        await using IReceivedBatch batch = await Messages.ReceiveAsync(Queue, SubQueueKind.Main, Next(1),
            CancellationToken);

        IReadOnlyList<SettleOutcome> outcomes = await batch.AbandonAsync([sequence], CancellationToken);
        int added = await batch.ReceiveMoreAsync(Next(1), CancellationToken);

        outcomes.ShouldBe([new SettleOutcome(sequence, ReceivedStatus.Abandoned)]);
        added.ShouldBe(1);
        ReceivedMessage again = batch.Messages.ShouldHaveSingleItem();
        (again.SequenceNumber, again.Status, again.Detail.DeliveryCount)
            .ShouldBe((sequence, ReceivedStatus.Locked, 2));
    }

    [Fact]
    public async Task Disposing_the_handle_releases_its_messages_to_the_next_receive()
    {
        long sequence = (await SeedAsync("release-1")).ShouldHaveSingleItem();
        IReceivedBatch first = await Messages.ReceiveAsync(Queue, SubQueueKind.Main, Next(1), CancellationToken);
        first.Messages.ShouldHaveSingleItem().SequenceNumber.ShouldBe(sequence);

        await first.DisposeAsync();
        await using IReceivedBatch second = await Messages.ReceiveAsync(Queue, SubQueueKind.Main, Next(1),
            CancellationToken);

        second.Messages.ShouldHaveSingleItem().SequenceNumber.ShouldBe(sequence);
    }

    [Fact]
    public async Task A_held_message_is_not_received_by_another_handle_and_is_still_peeked_and_counted()
    {
        await SeedAsync("held-a", "held-b");
        await using IReceivedBatch first = await Messages.ReceiveAsync(Queue, SubQueueKind.Main, Next(1),
            CancellationToken);

        await using IReceivedBatch second = await Messages.ReceiveAsync(Queue, SubQueueKind.Main, Next(2),
            CancellationToken);
        MessageCounts counts = await Messages.CountAsync(Queue, CancellationToken);

        first.Messages.ShouldHaveSingleItem().Detail.MessageId.ShouldBe("held-a");
        second.Messages.ShouldHaveSingleItem().Detail.MessageId.ShouldBe("held-b");
        (await ActiveAsync()).Select(message => message.MessageId).ShouldBe(["held-a", "held-b"]);
        counts.Active.Value.ShouldBe(2);
    }

    [Fact]
    public async Task Receive_on_an_empty_queue_returns_nothing_after_the_wait()
    {
        await SeedAsync();

        await using IReceivedBatch batch = await Messages.ReceiveAsync(Queue, SubQueueKind.Main,
            Next(5) with { MaxWait = WriteGuard.MinReceiveWait }, CancellationToken);

        batch.Messages.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_dead_letter_is_received_and_completed_from_the_dead_letter_sub_queue()
    {
        long sequence = (await SeedAsync("dead-1")).ShouldHaveSingleItem();
        (await Messages.DeadLetterAsync(Queue, [sequence], "TestReason", null, CancellationToken))
            .DeadLettered.ShouldBe(1);

        await using IReceivedBatch batch = await Messages.ReceiveAsync(Queue, SubQueueKind.DeadLetter, Next(1),
            CancellationToken);
        ReceivedMessage dead = batch.Messages.ShouldHaveSingleItem();
        IReadOnlyList<SettleOutcome> outcomes = await batch.CompleteAsync([dead.SequenceNumber], CancellationToken);

        (dead.Detail.MessageId, dead.Detail.DeadLetterReason).ShouldBe(("dead-1", "TestReason"));
        outcomes.ShouldHaveSingleItem().Status.ShouldBe(ReceivedStatus.Completed);
        (await Messages.PeekAsync(Queue, SubQueueKind.DeadLetter, null, 10, CancellationToken)).ShouldBeEmpty();
    }

    [Fact]
    public async Task DeadLetter_moves_a_held_message_with_its_reason_and_description()
    {
        long[] sequences = await SeedAsync("held-dead-1", "held-dead-2");
        await using IReceivedBatch batch = await Messages.ReceiveAsync(Queue, SubQueueKind.Main, Next(2),
            CancellationToken);
        batch.Messages.Count.ShouldBe(2);

        HeldDeadLetterResult result =
            await batch.DeadLetterAsync([sequences[1]], "TestReason", "set by hand", CancellationToken);
        await batch.AbandonAsync([sequences[0]], CancellationToken);

        result.Outcomes.ShouldBe([new SettleOutcome(sequences[1], ReceivedStatus.DeadLettered)]);
        result.ForwardedTo.ShouldBeNull();
        (await ActiveAsync()).ShouldHaveSingleItem().MessageId.ShouldBe("held-dead-1");
        MessageDetail dead = await DeadLetterAsync();
        (dead.MessageId, dead.DeadLetterReason, dead.DeadLetterErrorDescription)
            .ShouldBe(("held-dead-2", "TestReason", "set by hand"));
    }

    [Fact]
    public async Task Receive_and_delete_removes_three_of_five_and_keeps_them_readable()
    {
        await SeedAsync("gone-1", "gone-2", "gone-3", "stay-4", "stay-5");

        await using IReceivedBatch batch = await Messages.ReceiveAsync(Queue, SubQueueKind.Main,
            Next(3) with { Mode = ReceiveKind.ReceiveAndDelete }, CancellationToken);

        batch.Messages.Select(message => (message.Detail.MessageId, message.Status)).ShouldBe([
            ("gone-1", ReceivedStatus.Removed), ("gone-2", ReceivedStatus.Removed), ("gone-3", ReceivedStatus.Removed)
        ]);
        batch.Messages[0].Detail.Body.ToString().ShouldBe("{}");
        (await ActiveAsync()).Select(message => message.MessageId).ShouldBe(["stay-4", "stay-5"]);
    }

    [Fact]
    public async Task Receive_is_refused_on_a_session_queue_and_in_read_only_mode()
    {
        await using WebApplicationFactory<Program> readOnly =
            fixture.CreateFactory(new Dictionary<string, string?> { ["Explorer:ReadOnly"] = "true" });

        WriteRefusedException session = await Should.ThrowAsync<WriteRefusedException>(() =>
            Messages.ReceiveAsync(EntityAddress.ForQueue("resend-sessions"), SubQueueKind.Main, Next(1),
                CancellationToken));
        WriteRefusedException refused = await Should.ThrowAsync<WriteRefusedException>(() =>
            readOnly.Services.GetRequiredService<IMessageService>()
                .ReceiveAsync(Queue, SubQueueKind.Main, Next(1), CancellationToken));

        (session.Reason, refused.Reason).ShouldBe((WriteRefusal.SessionEntity, WriteRefusal.ReadOnly));
    }

    [Fact]
    public async Task Receive_mode_writes_no_body_or_property_value_to_the_log_at_trace()
    {
        await SeedAsync();
        const string bodyMarker = "body-marker-3c1e";
        const string propertyMarker = "property-marker-88af";
        const string reasonMarker = "reason-marker-47d0";
        const string descriptionMarker = "description-marker-a2b9";
        await using (ServiceBusSender sender = fixture.Client.CreateSender(QueueName))
        {
            await sender.SendMessageAsync(
                new ServiceBusMessage(bodyMarker)
                {
                    MessageId = "log-1", ApplicationProperties = { ["tenant"] = propertyMarker }
                }, CancellationToken);
        }

        CapturingLoggerProvider capture = new();
        await using WebApplicationFactory<Program> factory = fixture.CreateFactory(
            new Dictionary<string, string?> { ["Logging:LogLevel:Default"] = "Trace" },
            builder => builder.ConfigureLogging(logging => logging.AddProvider(capture)));
        IMessageService messages = factory.Services.GetRequiredService<IMessageService>();

        await using (IReceivedBatch batch =
                     await messages.ReceiveAsync(Queue, SubQueueKind.Main, Next(1), CancellationToken))
        {
            long sequence = batch.Messages.ShouldHaveSingleItem().SequenceNumber;
            await batch.AbandonAsync([sequence], CancellationToken);
            await batch.ReceiveMoreAsync(Next(1), CancellationToken);
            await batch.DeadLetterAsync([sequence], reasonMarker, descriptionMarker, CancellationToken);
        }

        await using (IReceivedBatch removed = await messages.ReceiveAsync(Queue, SubQueueKind.DeadLetter,
                         Next(1) with { Mode = ReceiveKind.ReceiveAndDelete }, CancellationToken))
        {
            removed.Messages.ShouldHaveSingleItem().Status.ShouldBe(ReceivedStatus.Removed);
        }

        capture.Entries.ShouldContain(entry => entry.Level == LogLevel.Trace, "Trace must reach the provider");
        capture.Entries.ShouldContain(entry => entry.Message.Contains("Received 1 messages"));
        foreach (string marker in new[] { bodyMarker, propertyMarker, reasonMarker, descriptionMarker })
        {
            capture.Entries.ShouldNotContain(entry => entry.Text.Contains(marker));
        }
    }

    /// <summary>
    /// The one dead letter, once a peek sees it: the emulator can show it a moment late.
    /// </summary>
    private async Task<MessageDetail> DeadLetterAsync()
    {
        DateTimeOffset until = DateTimeOffset.UtcNow.AddSeconds(10);
        while (true)
        {
            IReadOnlyList<MessageDetail> dead =
                await Messages.PeekDetailsAsync(Queue, SubQueueKind.DeadLetter, null, 10, CancellationToken);
            if (dead.Count > 0 || DateTimeOffset.UtcNow > until)
            {
                return dead.ShouldHaveSingleItem();
            }

            await Task.Delay(TimeSpan.FromMilliseconds(300), CancellationToken);
        }
    }

    /// <summary>
    /// A receive of up to this many messages; the wait is long because the emulator can lag after a purge.
    /// </summary>
    private static ReceiveOptions Next(int maxMessages)
    {
        return new ReceiveOptions
        {
            Mode = ReceiveKind.PeekLock, MaxMessages = maxMessages, MaxWait = WriteGuard.MaxReceiveWait
        };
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
