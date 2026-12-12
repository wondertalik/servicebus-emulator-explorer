using Azure.Messaging.ServiceBus;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using ServiceBusEmulatorExplorer.Models;
using ServiceBusEmulatorExplorer.Services;

namespace ServiceBusEmulatorExplorer.UnitTests.Services;

/// <summary>
/// The paths of the dead-letter action that a real emulator does not produce on demand: a queue that changes
/// between the check and the receive, a refusing broker, forwarding, cancellation.
/// </summary>
public sealed class DeadLetterPassTests
{
    private static readonly EntityAddress Orders = EntityAddress.ForQueue("orders");

    private readonly ServiceBusClient _client = Substitute.For<ServiceBusClient>();

    private readonly ServiceBusReceiver _receiver = Substitute.For<ServiceBusReceiver>();

    private readonly ServiceBusReceiver _peeker = Substitute.For<ServiceBusReceiver>();

    private readonly IEntityService _entities = Substitute.For<IEntityService>();

    private readonly ITestContextAccessor _testContextAccessor;

    private ServiceBusReceivedMessage[] _queue = [];

    public DeadLetterPassTests(ITestContextAccessor testContextAccessor)
    {
        _testContextAccessor = testContextAccessor;
        // The check peeks twice before the one receiver that receives; every later receiver peeks again.
        _client.CreateReceiver("orders", Arg.Any<ServiceBusReceiverOptions>())
            .Returns(_peeker, _peeker, _receiver, _peeker);
        _client.CreateReceiver("events", "all", Arg.Any<ServiceBusReceiverOptions>())
            .Returns(_peeker, _peeker, _receiver, _peeker);
        _peeker.PeekMessagesAsync(Arg.Any<int>(), Arg.Any<long?>(), Arg.Any<CancellationToken>())
            .Returns(call => (IReadOnlyList<ServiceBusReceivedMessage>)
            [
                .. _queue.Where(message => message.SequenceNumber >= (call.ArgAt<long?>(1) ?? 0))
                    .Take(call.ArgAt<int>(0))
            ]);
        _entities.GetPropertiesAsync(Arg.Any<EntityAddress>(), Arg.Any<CancellationToken>())
            .Returns(Properties(null));
    }

    private CancellationToken CancellationToken => _testContextAccessor.Current.CancellationToken;

    [Fact]
    public async Task DeadLetter_receives_exactly_as_many_messages_as_were_selected()
    {
        _queue = Messages(1, 5);
        _receiver.ReceiveMessagesAsync(Arg.Any<int>(), Arg.Any<TimeSpan?>(), Arg.Any<CancellationToken>())
            .Returns(_queue[..2]);

        DeadLetterResult result = await Service().DeadLetterAsync(Orders, [1, 2], "TestReason", "why",
            CancellationToken);

        result.Outcomes.ShouldBe([
            new DeadLetterOutcome(1, DeadLetterStatus.DeadLettered),
            new DeadLetterOutcome(2, DeadLetterStatus.DeadLettered)
        ]);
        await _receiver.Received(1)
            .ReceiveMessagesAsync(2, Arg.Any<TimeSpan?>(), Arg.Any<CancellationToken>());
        await _receiver.Received(2).DeadLetterMessageAsync(Arg.Any<ServiceBusReceivedMessage>(), "TestReason", "why",
            Arg.Any<CancellationToken>());
        await _receiver.DidNotReceive()
            .AbandonMessageAsync(Arg.Any<ServiceBusReceivedMessage>(), cancellationToken: Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task DeadLetter_puts_back_a_message_that_was_not_selected_and_reports_it_as_released()
    {
        _queue = Messages(1, 1);
        // After the check another message got in front: the receive hands that one out.
        ServiceBusReceivedMessage other = Messages(99, 1)[0];
        _receiver.ReceiveMessagesAsync(Arg.Any<int>(), Arg.Any<TimeSpan?>(), Arg.Any<CancellationToken>())
            .Returns([other]);

        DeadLetterResult result =
            await Service().DeadLetterAsync(Orders, [1], "TestReason", null, CancellationToken);

        result.Released.ShouldBe([99]);
        DeadLetterOutcome outcome = result.Outcomes.ShouldHaveSingleItem();
        outcome.Status.ShouldBe(DeadLetterStatus.NotProcessed);
        outcome.Error.ShouldNotBeNull().ShouldContain("still in the queue");
        await _receiver.Received(1).AbandonMessageAsync(other, cancellationToken: Arg.Any<CancellationToken>());
        await _receiver.Received(1)
            .ReceiveMessagesAsync(Arg.Any<int>(), Arg.Any<TimeSpan?>(), Arg.Any<CancellationToken>());
        await _receiver.DidNotReceive().DeadLetterMessageAsync(Arg.Any<ServiceBusReceivedMessage>(),
            Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task DeadLetter_receives_nothing_more_after_putting_back_a_message_that_was_not_selected()
    {
        _queue = Messages(1, 2);
        // Both selected messages are locked elsewhere: every receive would hand out the same other message.
        ServiceBusReceivedMessage other = Messages(99, 1)[0];
        _receiver.ReceiveMessagesAsync(Arg.Any<int>(), Arg.Any<TimeSpan?>(), Arg.Any<CancellationToken>())
            .Returns([other]);

        DeadLetterResult result =
            await Service().DeadLetterAsync(Orders, [1, 2], "TestReason", null, CancellationToken);

        result.Released.ShouldBe([99]);
        result.Outcomes.Select(outcome => outcome.Status)
            .ShouldBe([DeadLetterStatus.NotProcessed, DeadLetterStatus.NotProcessed]);
        await _receiver.Received(1).AbandonMessageAsync(other, cancellationToken: Arg.Any<CancellationToken>());
        await _receiver.Received(1)
            .ReceiveMessagesAsync(Arg.Any<int>(), Arg.Any<TimeSpan?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task DeadLetter_receives_nothing_more_after_a_failed_message_so_it_is_not_taken_again()
    {
        _queue = Messages(1, 3);
        // A short first batch; the failed message is put back and would lead the next batch.
        _receiver.ReceiveMessagesAsync(Arg.Any<int>(), Arg.Any<TimeSpan?>(), Arg.Any<CancellationToken>())
            .Returns([_queue[0]], [_queue[0], _queue[1]]);
        _receiver.DeadLetterMessageAsync(_queue[0], Arg.Any<string>(), Arg.Any<string>(),
                Arg.Any<CancellationToken>())
            .ThrowsAsync(new ServiceBusException("lock lost", ServiceBusFailureReason.MessageLockLost));

        DeadLetterResult result =
            await Service().DeadLetterAsync(Orders, [1, 2, 3], "TestReason", null, CancellationToken);

        result.Released.ShouldBeEmpty();
        result.Outcomes.Select(outcome => outcome.Status).ShouldBe(
            [DeadLetterStatus.Failed, DeadLetterStatus.NotProcessed, DeadLetterStatus.NotProcessed]);
        await _receiver.Received(1).AbandonMessageAsync(_queue[0], cancellationToken: Arg.Any<CancellationToken>());
        await _receiver.Received(1)
            .ReceiveMessagesAsync(Arg.Any<int>(), Arg.Any<TimeSpan?>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DeadLetter_that_times_out_says_the_outcome_is_not_known(bool brokerTimeout)
    {
        _queue = Messages(1, 1);
        _receiver.ReceiveMessagesAsync(Arg.Any<int>(), Arg.Any<TimeSpan?>(), Arg.Any<CancellationToken>())
            .Returns(_queue);
        _receiver.DeadLetterMessageAsync(_queue[0], Arg.Any<string>(), Arg.Any<string>(),
                Arg.Any<CancellationToken>())
            .ThrowsAsync(brokerTimeout
                ? new ServiceBusException("timed out", ServiceBusFailureReason.ServiceTimeout)
                : new OperationCanceledException());

        DeadLetterResult result =
            await Service().DeadLetterAsync(Orders, [1], "TestReason", null, CancellationToken);

        DeadLetterOutcome outcome = result.Outcomes.ShouldHaveSingleItem();
        outcome.Status.ShouldBe(DeadLetterStatus.Failed);
        outcome.Error.ShouldBe("Dead-lettering it timed out; whether it was dead-lettered is not known. Peek the " +
                               "dead-letter queue before trying again.");
    }

    [Fact]
    public async Task DeadLetter_reports_a_refusing_broker_as_failed_without_the_exception_text_and_goes_on()
    {
        _queue = Messages(1, 2);
        _receiver.ReceiveMessagesAsync(Arg.Any<int>(), Arg.Any<TimeSpan?>(), Arg.Any<CancellationToken>())
            .Returns(_queue);
        _receiver.DeadLetterMessageAsync(_queue[0], Arg.Any<string>(), Arg.Any<string>(),
                Arg.Any<CancellationToken>())
            .ThrowsAsync(new ServiceBusException("lock lost for secret-reason",
                ServiceBusFailureReason.MessageLockLost));

        DeadLetterResult result =
            await Service().DeadLetterAsync(Orders, [1, 2], "secret-reason", null, CancellationToken);

        result.Outcomes[0].Status.ShouldBe(DeadLetterStatus.Failed);
        string error = result.Outcomes[0].Error.ShouldNotBeNull();
        error.ShouldContain("MessageLockLost");
        error.ShouldNotContain("secret-reason");
        result.Outcomes[1].ShouldBe(new DeadLetterOutcome(2, DeadLetterStatus.DeadLettered));
        await _receiver.Received(1).AbandonMessageAsync(_queue[0], cancellationToken: Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task DeadLetter_refuses_when_messages_are_in_front_without_receiving()
    {
        _queue = Messages(1, 4);

        WriteRefusedException refused = await Should.ThrowAsync<WriteRefusedException>(() =>
            Service().DeadLetterAsync(Orders, [2, 4], "TestReason", null, CancellationToken));

        refused.Reason.ShouldBe(WriteRefusal.NotAtFront);
        refused.Message.ShouldContain("2 messages are in front");
        await _receiver.DidNotReceive()
            .ReceiveMessagesAsync(Arg.Any<int>(), Arg.Any<TimeSpan?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task DeadLetter_does_nothing_when_every_selected_message_is_gone()
    {
        _queue = Messages(5, 2);

        DeadLetterResult result =
            await Service().DeadLetterAsync(Orders, [1, 2], "TestReason", null, CancellationToken);

        result.Outcomes.ShouldBe([
            new DeadLetterOutcome(1, DeadLetterStatus.NotFound),
            new DeadLetterOutcome(2, DeadLetterStatus.NotFound)
        ]);
        await _receiver.DidNotReceive()
            .ReceiveMessagesAsync(Arg.Any<int>(), Arg.Any<TimeSpan?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task DeadLetter_cancelled_before_the_receive_changes_nothing_and_reports_not_processed()
    {
        _queue = Messages(1, 1);

        DeadLetterResult result =
            await Service().DeadLetterAsync(Orders, [1], "TestReason", null, new CancellationToken(true));

        result.Cancelled.ShouldBeTrue();
        result.Outcomes.ShouldBe([new DeadLetterOutcome(1, DeadLetterStatus.NotProcessed)]);
        await _receiver.DidNotReceive()
            .ReceiveMessagesAsync(Arg.Any<int>(), Arg.Any<TimeSpan?>(), Arg.Any<CancellationToken>());
        await _receiver.DidNotReceive().DeadLetterMessageAsync(Arg.Any<ServiceBusReceivedMessage>(),
            Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task DeadLetter_cancelled_during_a_receive_finishes_that_batch_and_receives_nothing_more()
    {
        _queue = Messages(1, 3);
        CancellationTokenSource caller = new();
        // The caller gives up while the receive is under way; it still returns two of the three.
        _receiver.ReceiveMessagesAsync(Arg.Any<int>(), Arg.Any<TimeSpan?>(), Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                caller.Cancel();
                return [_queue[0], _queue[1]];
            });

        DeadLetterResult result =
            await Service().DeadLetterAsync(Orders, [1, 2, 3], "TestReason", null, caller.Token);

        result.DeadLettered.ShouldBe(2);
        result.Cancelled.ShouldBeTrue();
        result.Outcomes[2].ShouldBe(new DeadLetterOutcome(3, DeadLetterStatus.NotProcessed));
        // The receive is not handed the caller's token, and each message is dead-lettered on its own timeout.
        await _receiver.Received(1).ReceiveMessagesAsync(Arg.Any<int>(), Arg.Any<TimeSpan?>(),
            Arg.Is<CancellationToken>(token => !token.CanBeCanceled));
        await _receiver.Received(2).DeadLetterMessageAsync(Arg.Any<ServiceBusReceivedMessage>(), "TestReason", null,
            Arg.Is<CancellationToken>(token => !token.IsCancellationRequested));
    }

    [Fact]
    public async Task DeadLetter_names_the_target_when_the_entity_forwards_its_dead_letters()
    {
        _queue = Messages(1, 1);
        _receiver.ReceiveMessagesAsync(Arg.Any<int>(), Arg.Any<TimeSpan?>(), Arg.Any<CancellationToken>())
            .Returns(_queue);
        _entities.GetPropertiesAsync(Orders, Arg.Any<CancellationToken>()).Returns(Properties("orders-failed"));

        DeadLetterResult result =
            await Service().DeadLetterAsync(Orders, [1], "TestReason", null, CancellationToken);

        result.ForwardedTo.ShouldBe("orders-failed");
    }

    [Fact]
    public async Task DeadLetter_on_a_subscription_receives_from_that_subscription()
    {
        _queue = Messages(1, 1);
        _receiver.ReceiveMessagesAsync(Arg.Any<int>(), Arg.Any<TimeSpan?>(), Arg.Any<CancellationToken>())
            .Returns(_queue);

        DeadLetterResult result = await Service().DeadLetterAsync(EntityAddress.ForSubscription("events", "all"), [1],
            "TestReason", null, CancellationToken);

        result.DeadLettered.ShouldBe(1);
        _client.DidNotReceive().CreateReceiver("events", Arg.Any<ServiceBusReceiverOptions>());
        _client.Received().CreateReceiver("events", "all",
            Arg.Is<ServiceBusReceiverOptions>(options => options.SubQueue == SubQueue.None));
    }

    [Fact]
    public async Task DeadLetter_refuses_a_selected_scheduled_message()
    {
        _queue =
        [
            ServiceBusModelFactory.ServiceBusReceivedMessage(body: BinaryData.FromString("{}"), messageId: "later",
                sequenceNumber: 3, serviceBusMessageState: ServiceBusMessageState.Scheduled)
        ];

        WriteRefusedException refused = await Should.ThrowAsync<WriteRefusedException>(() =>
            Service().DeadLetterAsync(Orders, [3], "TestReason", null, CancellationToken));

        refused.Reason.ShouldBe(WriteRefusal.NotReceivable);
        refused.Message.ShouldBe("Message 3 is scheduled; only active messages can be dead-lettered.");
    }

    private MessageService Service()
    {
        WriteGuard guard = new(Options.Create(TestOptions.Explorer()), _entities);
        return new MessageService(_client, guard, _entities, NullLogger<MessageService>.Instance);
    }

    private static EntityProperties Properties(string? forwardDeadLetteredMessagesTo)
    {
        return new EntityProperties
        {
            Kind = EntityKind.Queue,
            Status = "Active",
            DefaultMessageTimeToLive = TimeSpan.FromHours(1),
            ForwardDeadLetteredMessagesTo = forwardDeadLetteredMessagesTo
        };
    }

    private static ServiceBusReceivedMessage[] Messages(long first, int count)
    {
        return Enumerable.Range(0, count)
            .Select(i => ServiceBusModelFactory.ServiceBusReceivedMessage(
                body: BinaryData.FromString("{}"), messageId: $"order-{first + i}", sequenceNumber: first + i))
            .ToArray();
    }
}
