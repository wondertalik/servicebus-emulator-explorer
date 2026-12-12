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
/// The tests of this class run one after another and share one queue; each starts by emptying it.
/// </summary>
[Collection(EmulatorCollection.Name)]
public sealed class DeadLetterActionTests(EmulatorFixture fixture, ITestContextAccessor testContextAccessor)
{
    private const string QueueName = "dead-letter-action";

    private static readonly EntityAddress Queue = EntityAddress.ForQueue(QueueName);

    private IMessageService Messages => fixture.Factory.Services.GetRequiredService<IMessageService>();

    private CancellationToken CancellationToken => testContextAccessor.Current.CancellationToken;

    [Fact]
    public async Task DeadLetter_moves_the_only_message_with_its_reason_and_description()
    {
        long sequence = (await SeedAsync("only-1")).ShouldHaveSingleItem();

        DeadLetterResult result =
            await Messages.DeadLetterAsync(Queue, [sequence], "TestReason", "set by hand", CancellationToken);

        result.Outcomes.ShouldBe([new DeadLetterOutcome(sequence, DeadLetterStatus.DeadLettered)]);
        result.Released.ShouldBeEmpty();
        (result.ForwardedTo, result.Cancelled, result.Error).ShouldBe((null, false, null));
        (await ActiveAsync(Queue)).ShouldBeEmpty();
        MessageDetail dead = (await DeadLettersAsync(Queue, 1)).ShouldHaveSingleItem();
        dead.MessageId.ShouldBe("only-1");
        dead.DeadLetterReason.ShouldBe("TestReason");
        dead.DeadLetterErrorDescription.ShouldBe("set by hand");
    }

    [Fact]
    public async Task DeadLetter_moves_the_first_two_of_five_and_does_not_touch_the_others()
    {
        long[] sequences = await SeedAsync("five-1", "five-2", "five-3", "five-4", "five-5");

        DeadLetterResult result = await Messages.DeadLetterAsync(Queue, sequences[..2],
            WriteGuard.DefaultDeadLetterReason, null, CancellationToken);

        result.DeadLettered.ShouldBe(2);
        result.Released.ShouldBeEmpty();
        IReadOnlyList<MessageSummary> active = await ActiveAsync(Queue);
        active.Select(message => message.MessageId).ShouldBe(["five-3", "five-4", "five-5"]);
        active.ShouldAllBe(message => message.DeliveryCount == 0);
        (await DeadLettersAsync(Queue, 2)).Select(message => message.MessageId).Order()
            .ShouldBe(["five-1", "five-2"]);
    }

    [Fact]
    public async Task DeadLetter_refuses_a_selection_that_is_not_the_front_and_changes_nothing()
    {
        long[] sequences = await SeedAsync("front-1", "front-2", "front-3");

        WriteRefusedException refused = await Should.ThrowAsync<WriteRefusedException>(() =>
            Messages.DeadLetterAsync(Queue, [sequences[2]], "TestReason", null, CancellationToken));

        refused.Reason.ShouldBe(WriteRefusal.NotAtFront);
        refused.Message.ShouldContain("2 messages are in front");
        IReadOnlyList<MessageSummary> active = await ActiveAsync(Queue);
        active.Select(message => message.MessageId).ShouldBe(["front-1", "front-2", "front-3"]);
        active.ShouldAllBe(message => message.DeliveryCount == 0);
        (await Messages.PeekAsync(Queue, SubQueueKind.DeadLetter, null, 25, CancellationToken)).ShouldBeEmpty();
    }

    [Fact]
    public async Task DeadLetter_skips_a_scheduled_message_in_front_and_refuses_a_selected_one()
    {
        await ResetAsync();
        await using ServiceBusSender sender = fixture.Client.CreateSender(QueueName);
        long scheduled = await sender.ScheduleMessageAsync(new ServiceBusMessage("later") { MessageId = "later-1" },
            DateTimeOffset.UtcNow.AddMinutes(50), CancellationToken);
        try
        {
            await sender.SendMessageAsync(new ServiceBusMessage("now") { MessageId = "now-1" }, CancellationToken);
            long active = (await ActiveAsync(Queue)).ShouldHaveSingleItem().SequenceNumber;
            active.ShouldBeGreaterThan(scheduled);

            WriteRefusedException refused = await Should.ThrowAsync<WriteRefusedException>(() =>
                Messages.DeadLetterAsync(Queue, [scheduled], "TestReason", null, CancellationToken));
            DeadLetterResult result =
                await Messages.DeadLetterAsync(Queue, [active], "TestReason", null, CancellationToken);

            refused.Reason.ShouldBe(WriteRefusal.NotReceivable);
            refused.Message.ShouldContain("scheduled");
            result.Outcomes.ShouldBe([new DeadLetterOutcome(active, DeadLetterStatus.DeadLettered)]);
            (await DeadLettersAsync(Queue, 1)).ShouldHaveSingleItem().MessageId.ShouldBe("now-1");
        }
        finally
        {
            await sender.CancelScheduledMessageAsync(scheduled, CancellationToken.None);
        }
    }

    [Fact]
    public async Task DeadLetter_reports_a_message_another_receiver_took_as_not_found()
    {
        long[] sequences = await SeedAsync("race-1", "race-2");
        await using (ServiceBusReceiver other = fixture.Client.CreateReceiver(QueueName))
        {
            ServiceBusReceivedMessage first =
                await other.ReceiveMessageAsync(EmulatorFixture.ReceiveWait, CancellationToken);
            first.SequenceNumber.ShouldBe(sequences[0]);
            await other.CompleteMessageAsync(first, CancellationToken);
        }

        DeadLetterResult result =
            await Messages.DeadLetterAsync(Queue, sequences, "TestReason", null, CancellationToken);

        result.Outcomes.ShouldBe([
            new DeadLetterOutcome(sequences[0], DeadLetterStatus.NotFound),
            new DeadLetterOutcome(sequences[1], DeadLetterStatus.DeadLettered)
        ]);
        (await DeadLettersAsync(Queue, 1)).ShouldHaveSingleItem().MessageId.ShouldBe("race-2");
    }

    [Fact]
    public async Task DeadLetter_keeps_a_reason_and_a_description_of_4096_characters_unchanged()
    {
        long sequence = (await SeedAsync("long-1")).ShouldHaveSingleItem();
        string reason = new('r', WriteGuard.MaxDeadLetterTextLength);
        string description = new('d', WriteGuard.MaxDeadLetterTextLength);

        DeadLetterResult result =
            await Messages.DeadLetterAsync(Queue, [sequence], reason, description, CancellationToken);

        result.DeadLettered.ShouldBe(1);
        MessageDetail dead = (await DeadLettersAsync(Queue, 1)).ShouldHaveSingleItem();
        dead.DeadLetterReason.ShouldBe(reason);
        dead.DeadLetterErrorDescription.ShouldBe(description);
    }

    [Fact]
    public async Task DeadLetter_refuses_an_invalid_reason_before_anything_is_received()
    {
        long sequence = (await SeedAsync("invalid-1")).ShouldHaveSingleItem();

        WriteRefusedException refused = await Should.ThrowAsync<WriteRefusedException>(() =>
            Messages.DeadLetterAsync(Queue, [sequence], " ", null, CancellationToken));

        refused.Reason.ShouldBe(WriteRefusal.InvalidDeadLetterReason);
        (await ActiveAsync(Queue)).ShouldHaveSingleItem().DeliveryCount.ShouldBe(0);
    }

    [Fact]
    public async Task DeadLetter_is_refused_on_a_session_queue()
    {
        WriteRefusedException refused = await Should.ThrowAsync<WriteRefusedException>(() =>
            Messages.DeadLetterAsync(EntityAddress.ForQueue("resend-sessions"), [1], "TestReason", null,
                CancellationToken));

        refused.Reason.ShouldBe(WriteRefusal.SessionEntity);
    }

    [Fact]
    public async Task DeadLetter_writes_no_reason_description_or_body_to_the_log_at_trace()
    {
        await ResetAsync();
        const string bodyMarker = "body-marker-7f3a";
        const string reasonMarker = "reason-marker-91cd";
        const string descriptionMarker = "description-marker-5be2";
        await using (ServiceBusSender sender = fixture.Client.CreateSender(QueueName))
        {
            await sender.SendMessageAsync(new ServiceBusMessage(bodyMarker) { MessageId = "log-1" },
                CancellationToken);
        }

        long sequence = (await ActiveAsync(Queue)).ShouldHaveSingleItem().SequenceNumber;
        CapturingLoggerProvider capture = new();
        await using WebApplicationFactory<Program> factory = fixture.CreateFactory(
            new Dictionary<string, string?> { ["Logging:LogLevel:Default"] = "Trace" },
            builder => builder.ConfigureLogging(logging => logging.AddProvider(capture)));
        IMessageService messages = factory.Services.GetRequiredService<IMessageService>();

        DeadLetterResult result = await messages.DeadLetterAsync(Queue, [sequence], reasonMarker, descriptionMarker,
            CancellationToken);
        WriteRefusedException refused = await Should.ThrowAsync<WriteRefusedException>(() =>
            messages.DeadLetterAsync(Queue, [sequence], new string('x', 5000) + reasonMarker, descriptionMarker,
                CancellationToken));

        result.DeadLettered.ShouldBe(1);
        refused.Message.ShouldNotContain(reasonMarker);
        capture.Entries.ShouldContain(entry => entry.Level == LogLevel.Trace, "Trace must reach the provider");
        capture.Entries.ShouldContain(entry => entry.Message.Contains("Dead-lettered 1 of 1"));
        foreach (string marker in new[] { bodyMarker, reasonMarker, descriptionMarker })
        {
            capture.Entries.ShouldNotContain(entry =>
                entry.Text.Contains(marker));
        }
    }

    /// <summary>
    /// Empties the queue, sends one message per ID and returns their sequence numbers in that order.
    /// </summary>
    private async Task<long[]> SeedAsync(params string[] messageIds)
    {
        await ResetAsync();
        await using ServiceBusSender sender = fixture.Client.CreateSender(QueueName);
        foreach (string messageId in messageIds)
        {
            await sender.SendMessageAsync(new ServiceBusMessage("{}") { MessageId = messageId }, CancellationToken);
        }

        IReadOnlyList<MessageSummary> active = await ActiveAsync(Queue);
        active.Select(message => message.MessageId).ShouldBe(messageIds);
        return [.. active.Select(message => message.SequenceNumber)];
    }

    private async Task ResetAsync()
    {
        await Messages.PurgeAsync(Queue, SubQueueKind.Main, CancellationToken);
        await Messages.PurgeAsync(Queue, SubQueueKind.DeadLetter, CancellationToken);
    }

    private async Task<IReadOnlyList<MessageSummary>> ActiveAsync(EntityAddress entity)
    {
        return
        [
            .. (await Messages.PeekAsync(entity, SubQueueKind.Main, null, 100, CancellationToken))
            .Where(message => message.State == "Active")
        ];
    }

    /// <summary>
    /// The dead letters, once a peek sees as many as expected: the emulator can show them a moment late.
    /// </summary>
    private async Task<IReadOnlyList<MessageDetail>> DeadLettersAsync(EntityAddress entity, int expected)
    {
        DateTimeOffset until = DateTimeOffset.UtcNow.AddSeconds(10);
        while (true)
        {
            IReadOnlyList<MessageDetail> dead =
                await Messages.PeekDetailsAsync(entity, SubQueueKind.DeadLetter, null, 100, CancellationToken);
            if (dead.Count >= expected || DateTimeOffset.UtcNow > until)
            {
                dead.Count.ShouldBe(expected);
                return dead;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(300), CancellationToken);
        }
    }
}
