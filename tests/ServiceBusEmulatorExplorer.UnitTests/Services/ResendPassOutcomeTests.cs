using Azure.Messaging.ServiceBus;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using ServiceBusEmulatorExplorer.Models;
using ServiceBusEmulatorExplorer.Services;

namespace ServiceBusEmulatorExplorer.UnitTests.Services;

/// <summary>
/// What a re-send pass reports when it ends early: on an error, on a message that comes round again, or with a
/// selected message it never received. The dead-letter queue is a small fake broker: an abandoned message can be
/// received again at once, and a receive hands out as many messages as the test allows.
/// </summary>
public sealed class ResendPassOutcomeTests
{
    private static readonly EntityAddress Orders = EntityAddress.ForQueue("orders");

    // A bare [] after the first value would bind to Returns' params array instead of meaning "no messages".
    private static readonly IReadOnlyList<ServiceBusReceivedMessage> None = [];

    private readonly ServiceBusClient _client = Substitute.For<ServiceBusClient>();

    private readonly ServiceBusReceiver _dead = Substitute.For<ServiceBusReceiver>();

    private readonly IEntityService _entities = Substitute.For<IEntityService>();

    private readonly ServiceBusReceiver _main = Substitute.For<ServiceBusReceiver>();

    private readonly ServiceBusSender _sender = Substitute.For<ServiceBusSender>();

    private readonly ITestContextAccessor _testContextAccessor;

    /// <summary>
    /// Every dead letter, locked or not, as a peek sees them.
    /// </summary>
    private readonly SortedDictionary<long, ServiceBusReceivedMessage> _deadLetters = [];

    /// <summary>
    /// Dead letters a receive can hand out, in the order it does.
    /// </summary>
    private readonly List<ServiceBusReceivedMessage> _receivable = [];

    /// <summary>
    /// Copies on the main queue, as the verifying peek sees them.
    /// </summary>
    private readonly List<ServiceBusReceivedMessage> _onQueue = [];

    private readonly List<int> _receiveSizes = [];

    private int _perReceive = int.MaxValue;

    public ResendPassOutcomeTests(ITestContextAccessor testContextAccessor)
    {
        _testContextAccessor = testContextAccessor;
        _client.CreateReceiver("orders", Arg.Is<ServiceBusReceiverOptions>(o => o.SubQueue == SubQueue.DeadLetter))
            .Returns(_dead);
        _client.CreateReceiver("orders", Arg.Is<ServiceBusReceiverOptions>(o => o.SubQueue == SubQueue.None))
            .Returns(_main);
        _client.CreateSender("orders").Returns(_sender);

        _dead.ReceiveMessagesAsync(Arg.Any<int>(), Arg.Any<TimeSpan?>(), Arg.Any<CancellationToken>())
            .Returns(call => Receive(call.ArgAt<int>(0)));
        _dead.AbandonMessageAsync(Arg.Any<ServiceBusReceivedMessage>(), Arg.Any<IDictionary<string, object>>(),
                Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask)
            .AndDoes(call => Release(call.ArgAt<ServiceBusReceivedMessage>(0)));
        _dead.CompleteMessageAsync(Arg.Any<ServiceBusReceivedMessage>(), Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask)
            .AndDoes(call => _deadLetters.Remove(call.ArgAt<ServiceBusReceivedMessage>(0).SequenceNumber));
        _dead.PeekMessagesAsync(Arg.Any<int>(), Arg.Any<long?>(), Arg.Any<CancellationToken>())
            .Returns(call => Peek(_deadLetters.Values, call.ArgAt<int>(0), call.ArgAt<long?>(1)));
        _dead.PeekMessageAsync(Arg.Any<long?>(), Arg.Any<CancellationToken>())
            .Returns(call => Peek(_deadLetters.Values, 1, call.ArgAt<long?>(0)).FirstOrDefault());
        _main.PeekMessagesAsync(Arg.Any<int>(), Arg.Any<long?>(), Arg.Any<CancellationToken>())
            .Returns(call => Peek(_onQueue, call.ArgAt<int>(0), call.ArgAt<long?>(1)));
    }

    private CancellationToken CancellationToken => _testContextAccessor.Current.CancellationToken;

    [Fact]
    public async Task Resend_holds_a_message_whose_send_failed_so_later_ones_are_not_reported_not_found()
    {
        DeadLetters(3, 4, 5);
        _perReceive = 1;
        _sender.SendMessageAsync(Arg.Any<ServiceBusMessage>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new ServiceBusException("Quota exceeded", ServiceBusFailureReason.QuotaExceeded));

        ResendResult result = await Service().ResendDeadLettersAsync(Orders, [3, 4, 5], CancellationToken);

        Statuses(result).ShouldBe([(3L, ResendStatus.Failed), (4L, ResendStatus.Failed), (5L, ResendStatus.Failed)]);
        _deadLetters.Keys.ShouldBe([3L, 4L, 5L]);
        // Released when the pass ended, so nothing stays locked.
        _receivable.Select(message => message.SequenceNumber).ShouldBe([3L, 4L, 5L], ignoreOrder: true);
    }

    [Fact]
    public async Task Resend_keeping_the_id_holds_a_message_whose_check_failed_so_later_ones_are_not_not_found()
    {
        DeadLetters(3, 4, 5);
        DuplicateDetection();
        _perReceive = 1;
        _main.PeekMessagesAsync(Arg.Any<int>(), Arg.Any<long?>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new ServiceBusException("Peek failed", ServiceBusFailureReason.ServiceTimeout));

        ResendSelection selection = await ResendKeepingIdsAsync();

        Statuses(selection.Result).ShouldBe(
            [(3L, ResendStatus.Failed), (4L, ResendStatus.Failed), (5L, ResendStatus.Failed)]);
        await _sender.DidNotReceive().SendMessageAsync(Arg.Any<ServiceBusMessage>(), Arg.Any<CancellationToken>());
        _receivable.Count.ShouldBe(3);
    }

    /// <summary>
    /// Waits the full 10 seconds for the copy of the first message, which the fake broker drops.
    /// </summary>
    [Fact]
    public async Task Resend_keeping_the_id_holds_a_dropped_duplicate_so_later_ones_are_not_reported_not_found()
    {
        DeadLetters(3, 4, 5);
        DuplicateDetection();
        _perReceive = 1;
        CopiesArriveExcept("order-3");

        ResendSelection selection = await ResendKeepingIdsAsync();

        Statuses(selection.Result).ShouldBe(
        [
            (3L, ResendStatus.DroppedAsDuplicate), (4L, ResendStatus.Resent), (5L, ResendStatus.Resent)
        ]);
        _deadLetters.Keys.ShouldBe([3L]);
        _receivable.Select(message => message.SequenceNumber).ShouldBe([3L]);
    }

    [Fact]
    public async Task Resend_keeping_the_id_with_verification_receives_one_message_at_a_time()
    {
        DeadLetters(3, 4, 5);
        DuplicateDetection();
        CopiesArriveExcept();

        ResendSelection selection = await ResendKeepingIdsAsync();

        Statuses(selection.Result).ShouldBe(
            [(3L, ResendStatus.Resent), (4L, ResendStatus.Resent), (5L, ResendStatus.Resent)]);
        _receiveSizes.ShouldAllBe(size => size == 1);
    }

    [Fact]
    public async Task Resend_without_verification_still_receives_in_batches()
    {
        DeadLetters(3, 4, 5);

        ResendResult result = await Service().ResendDeadLettersAsync(Orders, [3, 4, 5], CancellationToken);

        result.AllResent.ShouldBeTrue();
        _receiveSizes.ShouldBe([100]);
    }

    [Fact]
    public async Task Resend_stopped_by_a_failing_receive_keeps_what_it_did_and_reports_the_rest_as_not_processed()
    {
        DeadLetters(3, 4, 5);
        int receives = 0;
        _dead.ReceiveMessagesAsync(Arg.Any<int>(), Arg.Any<TimeSpan?>(), Arg.Any<CancellationToken>())
            .Returns(_ => ++receives == 1
                ? Receive(1)
                : throw new ServiceBusException("Connection lost",
                    ServiceBusFailureReason.ServiceCommunicationProblem));

        ResendResult result = await Service().ResendDeadLettersAsync(Orders, [3, 4, 5], CancellationToken);

        Statuses(result).ShouldBe(
            [(3L, ResendStatus.Resent), (4L, ResendStatus.NotProcessed), (5L, ResendStatus.NotProcessed)]);
        result.Error.ShouldNotBeNull().ShouldContain("Connection lost");
        result.Cancelled.ShouldBeFalse();
        result.Resent.ShouldBe(1);
        result.Outcomes[1].Error.ShouldNotBeNull().ShouldContain("stopped on an error");
        _deadLetters.Keys.ShouldBe([4L, 5L]);
    }

    [Fact]
    public async Task Resend_stopped_by_a_failing_peek_after_an_empty_receive_keeps_what_it_did()
    {
        DeadLetters(3, 4);
        _perReceive = 1;
        // Message 4 is locked elsewhere: a receive does not hand it out, and the peek that looks for it fails.
        _receivable.RemoveAt(1);
        _dead.PeekMessagesAsync(Arg.Any<int>(), Arg.Any<long?>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new ServiceBusException("Peek failed", ServiceBusFailureReason.ServiceTimeout));

        ResendResult result = await Service().ResendDeadLettersAsync(Orders, [3, 4], CancellationToken);

        Statuses(result).ShouldBe([(3L, ResendStatus.Resent), (4L, ResendStatus.NotProcessed)]);
        result.Error.ShouldNotBeNull().ShouldContain("Peek failed");
    }

    /// <summary>
    /// Nothing the client does can be made to throw outside the handling of one message, so the logger does: the
    /// warning about the second message's failed send throws, which escapes that handling.
    /// </summary>
    [Fact]
    public async Task Resend_keeps_the_outcomes_when_handling_one_message_throws_unexpectedly()
    {
        const string marker = "unexpected-marker-4e1b";
        DeadLetters(3, 4, 5);
        _perReceive = 1;
        _sender.SendMessageAsync(Arg.Is<ServiceBusMessage>(message => message.MessageId == "order-4"),
                Arg.Any<CancellationToken>())
            .ThrowsAsync(new ServiceBusException("Quota exceeded", ServiceBusFailureReason.QuotaExceeded));
        ThrowingLogger logger = new(text => text.StartsWith("Re-sending message 4 failed"), marker);

        ResendResult result = await Service(logger).ResendDeadLettersAsync(Orders, [3, 4, 5], CancellationToken);

        Statuses(result).ShouldBe(
            [(3L, ResendStatus.Resent), (4L, ResendStatus.Failed), (5L, ResendStatus.NotProcessed)]);
        result.Outcomes[1].Error.ShouldNotBeNull().ShouldContain("check the queue");
        result.Outcomes[1].Error.ShouldNotBeNull().ShouldNotContain(marker);
        result.Error.ShouldNotBeNull().ShouldNotContain(marker);
        // Nothing stays locked: the message that could not be handled was released with the rest.
        _receivable.Select(message => message.SequenceNumber).ShouldBe([4L, 5L]);
        _deadLetters.Keys.ShouldBe([4L, 5L]);
    }

    [Fact]
    public async Task Resend_that_fails_before_anything_was_handled_still_throws()
    {
        DeadLetters(3);
        _dead.ReceiveMessagesAsync(Arg.Any<int>(), Arg.Any<TimeSpan?>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new ServiceBusException("No such queue", ServiceBusFailureReason.MessagingEntityNotFound));

        ServiceBusException exception = await Should.ThrowAsync<ServiceBusException>(() =>
            Service().ResendDeadLettersAsync(Orders, [3], CancellationToken));

        exception.Reason.ShouldBe(ServiceBusFailureReason.MessagingEntityNotFound);
    }

    [Fact]
    public async Task Resend_reports_a_selected_message_still_dead_lettered_after_the_pass_as_not_processed()
    {
        DeadLetters(3, 4);
        // Message 4 is locked by another receiver; message 3 comes round again, which ends the pass.
        _receivable.RemoveAt(1);
        _dead.ReceiveMessagesAsync(Arg.Any<int>(), Arg.Any<TimeSpan?>(), Arg.Any<CancellationToken>())
            .Returns([_deadLetters[3]], [_deadLetters[3]], None);
        _sender.SendMessageAsync(Arg.Any<ServiceBusMessage>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new ServiceBusException("Quota exceeded", ServiceBusFailureReason.QuotaExceeded));

        ResendResult result = await Service().ResendDeadLettersAsync(Orders, [3, 4], CancellationToken);

        Statuses(result).ShouldBe([(3L, ResendStatus.Failed), (4L, ResendStatus.NotProcessed)]);
        result.Outcomes[1].Error.ShouldNotBeNull().ShouldContain("still dead-lettered");
        result.Cancelled.ShouldBeFalse();
        result.Error.ShouldBeNull();
    }

    [Fact]
    public async Task Resend_reports_not_found_only_for_a_sequence_number_a_peek_no_longer_finds()
    {
        DeadLetters(3, 6);

        ResendResult result = await Service().ResendDeadLettersAsync(Orders, [3, 4, 5], CancellationToken);

        Statuses(result).ShouldBe(
            [(3L, ResendStatus.Resent), (4L, ResendStatus.NotFound), (5L, ResendStatus.NotFound)]);
        result.Outcomes[1].Error.ShouldBeNull();
        // The unselected message read on the way was released.
        _receivable.Select(message => message.SequenceNumber).ShouldBe([6L]);
    }

    [Fact]
    public async Task Resend_says_so_when_it_cannot_check_whether_an_unreceived_message_is_still_there()
    {
        DeadLetters(3);
        int peeks = 0;
        _dead.PeekMessagesAsync(Arg.Any<int>(), Arg.Any<long?>(), Arg.Any<CancellationToken>())
            .Returns(_ => ++peeks == 1
                ? None
                : throw new ServiceBusException("Peek failed", ServiceBusFailureReason.ServiceTimeout));

        ResendResult result = await Service().ResendDeadLettersAsync(Orders, [3, 9], CancellationToken);

        Statuses(result).ShouldBe([(3L, ResendStatus.Resent), (9L, ResendStatus.NotProcessed)]);
        result.Outcomes[1].Error.ShouldNotBeNull().ShouldContain("could not be checked");
    }

    /// <summary>
    /// The emulator can answer a receive with nothing while messages remain. The check that a selected message is
    /// still there must find it behind any number of others.
    /// </summary>
    [Fact]
    public async Task Resend_goes_on_after_an_empty_receive_for_a_selected_message_behind_more_than_1000_others()
    {
        DeadLetters([.. Enumerable.Range(1, 1500).Select(number => (long) number), 2000]);
        int receives = 0;
        _dead.ReceiveMessagesAsync(Arg.Any<int>(), Arg.Any<TimeSpan?>(), Arg.Any<CancellationToken>())
            .Returns(_ => ++receives == 1 ? None : [_deadLetters[2000]]);

        ResendResult result = await Service().ResendDeadLettersAsync(Orders, [2000], CancellationToken);

        Statuses(result).ShouldBe([(2000L, ResendStatus.Resent)]);
    }

    private void DeadLetters(params long[] sequenceNumbers)
    {
        foreach (long sequenceNumber in sequenceNumbers)
        {
            ServiceBusReceivedMessage message = ServiceBusModelFactory.ServiceBusReceivedMessage(
                body: BinaryData.FromString("""{"k":"v"}"""), messageId: $"order-{sequenceNumber}",
                sequenceNumber: sequenceNumber);
            _deadLetters.Add(sequenceNumber, message);
            _receivable.Add(message);
        }
    }

    private void DuplicateDetection()
    {
        _entities.GetResendTargetRequiresDuplicateDetectionAsync(Orders, Arg.Any<CancellationToken>()).Returns(true);
    }

    /// <summary>
    /// A sent copy shows up on the queue, unless the broker drops it as a duplicate.
    /// </summary>
    private void CopiesArriveExcept(params string[] droppedMessageIds)
    {
        long next = 100;
        _sender.SendMessageAsync(Arg.Any<ServiceBusMessage>(), Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask)
            .AndDoes(call =>
            {
                string messageId = call.ArgAt<ServiceBusMessage>(0).MessageId;
                if (!droppedMessageIds.Contains(messageId))
                {
                    _onQueue.Add(ServiceBusModelFactory.ServiceBusReceivedMessage(
                        body: BinaryData.FromString("{}"), messageId: messageId, sequenceNumber: next++));
                }
            });
    }

    private IReadOnlyList<ServiceBusReceivedMessage> Receive(int maxMessages)
    {
        _receiveSizes.Add(maxMessages);
        List<ServiceBusReceivedMessage> batch = [.. _receivable.Take(Math.Min(maxMessages, _perReceive))];
        _receivable.RemoveRange(0, batch.Count);
        return batch;
    }

    /// <summary>
    /// A released message is receivable again at once, in sequence order.
    /// </summary>
    private void Release(ServiceBusReceivedMessage message)
    {
        _receivable.Add(message);
        _receivable.Sort((left, right) => left.SequenceNumber.CompareTo(right.SequenceNumber));
    }

    private static IReadOnlyList<ServiceBusReceivedMessage> Peek(IEnumerable<ServiceBusReceivedMessage> messages,
        int maxMessages, long? fromSequenceNumber)
    {
        return [.. messages.Where(message => message.SequenceNumber >= (fromSequenceNumber ?? 0)).Take(maxMessages)];
    }

    private static IEnumerable<(long SequenceNumber, ResendStatus Status)> Statuses(ResendResult result)
    {
        return result.Outcomes.Select(outcome => (outcome.SequenceNumber, outcome.Status));
    }

    private Task<ResendSelection> ResendKeepingIdsAsync()
    {
        return Service().ResendDeadLettersAsync(Orders, DeadLetterSelector.ByBodyField("k", "v"), true,
            MessageIdMode.Keep, CancellationToken);
    }

    private MessageService Service(ILogger<MessageService>? logger = null)
    {
        WriteGuard guard = new(Options.Create(TestOptions.Explorer()), _entities);
        return new MessageService(_client, guard, _entities, logger ?? NullLogger<MessageService>.Instance);
    }

    /// <summary>
    /// Throws when it is asked to write a matching entry.
    /// </summary>
    private sealed class ThrowingLogger(Func<string, bool> matches, string exceptionMessage) : ILogger<MessageService>
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull
        {
            return null;
        }

        public bool IsEnabled(LogLevel logLevel)
        {
            return true;
        }

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (matches(formatter(state, exception)))
            {
                throw new InvalidOperationException(exceptionMessage);
            }
        }
    }
}
