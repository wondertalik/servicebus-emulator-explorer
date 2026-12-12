using Azure.Messaging.ServiceBus;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using ServiceBusEmulatorExplorer.Models;
using ServiceBusEmulatorExplorer.Services;

namespace ServiceBusEmulatorExplorer.UnitTests.Services;

/// <summary>
/// The handle of Receive mode against a substituted client: what it holds, what it releases, and the paths a
/// real emulator does not produce on demand.
/// </summary>
public sealed class ReceivedBatchTests
{
    private static readonly EntityAddress Orders = EntityAddress.ForQueue("orders");

    private static readonly ReceiveOptions One = new() { MaxMessages = 1, MaxWait = TimeSpan.FromSeconds(10) };

    private readonly ServiceBusClient _client = Substitute.For<ServiceBusClient>();

    private readonly ServiceBusReceiver _receiver = Substitute.For<ServiceBusReceiver>();

    private readonly IEntityService _entities = Substitute.For<IEntityService>();

    private readonly ITestContextAccessor _testContextAccessor;

    public ReceivedBatchTests(ITestContextAccessor testContextAccessor)
    {
        _testContextAccessor = testContextAccessor;
        _client.CreateReceiver("orders", Arg.Any<ServiceBusReceiverOptions>()).Returns(_receiver);
    }

    private CancellationToken CancellationToken => _testContextAccessor.Current.CancellationToken;

    [Fact]
    public async Task Receive_returns_the_messages_as_locked_with_their_lock_time_and_without_prefetch()
    {
        DateTimeOffset lockedUntil = DateTimeOffset.UtcNow.AddMinutes(1);
        Hands(Message(7, lockedUntil));

        await using IReceivedBatch batch = await Service().ReceiveAsync(Orders, SubQueueKind.Main,
            new ReceiveOptions { MaxMessages = 5, MaxWait = TimeSpan.FromSeconds(3) }, CancellationToken);

        ReceivedMessage message = batch.Messages.ShouldHaveSingleItem();
        (message.SequenceNumber, message.Status, message.LockedUntil, message.Detail.MessageId)
            .ShouldBe((7, ReceivedStatus.Locked, lockedUntil, "order-7"));
        await _receiver.Received(1).ReceiveMessagesAsync(5, TimeSpan.FromSeconds(3), Arg.Any<CancellationToken>());
        _client.Received(1).CreateReceiver("orders", Arg.Is<ServiceBusReceiverOptions>(options =>
            options.PrefetchCount == 0 && options.ReceiveMode == ServiceBusReceiveMode.PeekLock
                                       && options.SubQueue == SubQueue.None));
    }

    [Fact]
    public async Task Receive_reads_the_dead_letter_sub_queue_when_asked()
    {
        Hands();

        await using IReceivedBatch batch =
            await Service().ReceiveAsync(Orders, SubQueueKind.DeadLetter, One, CancellationToken);

        batch.Messages.ShouldBeEmpty();
        _client.Received(1).CreateReceiver("orders",
            Arg.Is<ServiceBusReceiverOptions>(options => options.SubQueue == SubQueue.DeadLetter));
    }

    [Fact]
    public async Task Complete_and_abandon_settle_only_the_named_messages()
    {
        ServiceBusReceivedMessage[] messages = [Message(1), Message(2), Message(3)];
        Hands(messages);
        await using IReceivedBatch batch = await Service().ReceiveAsync(Orders, SubQueueKind.Main, One,
            CancellationToken);

        IReadOnlyList<SettleOutcome> completed = await batch.CompleteAsync([1], CancellationToken);
        IReadOnlyList<SettleOutcome> abandoned = await batch.AbandonAsync([2], CancellationToken);

        completed.ShouldBe([new SettleOutcome(1, ReceivedStatus.Completed)]);
        abandoned.ShouldBe([new SettleOutcome(2, ReceivedStatus.Abandoned)]);
        batch.Messages.Select(message => message.Status)
            .ShouldBe([ReceivedStatus.Completed, ReceivedStatus.Abandoned, ReceivedStatus.Locked]);
        await _receiver.Received(1).CompleteMessageAsync(messages[0], Arg.Any<CancellationToken>());
        await _receiver.Received(1).AbandonMessageAsync(messages[1], cancellationToken: Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task An_action_on_a_message_that_is_not_locked_here_fails_without_a_call_to_the_broker()
    {
        Hands(Message(1));
        await using IReceivedBatch batch = await Service().ReceiveAsync(Orders, SubQueueKind.Main, One,
            CancellationToken);
        await batch.CompleteAsync([1], CancellationToken);

        IReadOnlyList<SettleOutcome> again = await batch.CompleteAsync([1, 99], CancellationToken);

        again.Select(outcome => (outcome.SequenceNumber, outcome.Status))
            .ShouldBe([(1, ReceivedStatus.Failed), (99, ReceivedStatus.Failed)]);
        again.ShouldAllBe(outcome => outcome.Error == "This page does not hold a lock on it.");
        ReceivedMessage completed = batch.Messages.ShouldHaveSingleItem();
        (completed.Status, completed.Error).ShouldBe((ReceivedStatus.Completed, null));
        await _receiver.Received(1)
            .CompleteMessageAsync(Arg.Any<ServiceBusReceivedMessage>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_lock_whose_time_has_passed_shows_as_expired()
    {
        Hands(Message(1, DateTimeOffset.UtcNow.AddSeconds(-1)), Message(2));

        await using IReceivedBatch batch = await Service().ReceiveAsync(Orders, SubQueueKind.Main, One,
            CancellationToken);

        batch.Messages.Select(message => message.Status)
            .ShouldBe([ReceivedStatus.LockExpired, ReceivedStatus.Locked]);
    }

    [Fact]
    public async Task Dispose_abandons_what_is_still_locked_and_closes_the_receiver_once()
    {
        ServiceBusReceivedMessage[] messages = [Message(1), Message(2), Message(3)];
        Hands(messages);
        IReceivedBatch batch = await Service().ReceiveAsync(Orders, SubQueueKind.Main, One, CancellationToken);
        await batch.CompleteAsync([1], CancellationToken);
        await batch.AbandonAsync([2], CancellationToken);
        _receiver.ClearReceivedCalls();

        await batch.DisposeAsync();
        await batch.DisposeAsync();

        await _receiver.Received(1).AbandonMessageAsync(messages[2], cancellationToken: Arg.Any<CancellationToken>());
        await _receiver.Received(1)
            .AbandonMessageAsync(Arg.Any<ServiceBusReceivedMessage>(), cancellationToken: Arg.Any<CancellationToken>());
        await _receiver.Received(1).DisposeAsync();
    }

    [Fact]
    public async Task Dispose_does_not_follow_the_callers_cancellation()
    {
        Hands(Message(1));
        using CancellationTokenSource caller = CancellationTokenSource.CreateLinkedTokenSource(CancellationToken);
        IReceivedBatch batch = await Service().ReceiveAsync(Orders, SubQueueKind.Main, One, caller.Token);
        await caller.CancelAsync();

        await batch.DisposeAsync();

        await _receiver.Received(1).AbandonMessageAsync(Arg.Any<ServiceBusReceivedMessage>(),
            cancellationToken: Arg.Is<CancellationToken>(token => !token.IsCancellationRequested));
    }

    [Fact]
    public async Task Dispose_closes_the_receiver_and_does_not_throw_when_an_abandon_and_the_close_fail()
    {
        Hands(Message(1), Message(2));
        _receiver.AbandonMessageAsync(Arg.Any<ServiceBusReceivedMessage>(),
                cancellationToken: Arg.Any<CancellationToken>())
            .ThrowsAsync(new ServiceBusException("broken", ServiceBusFailureReason.ServiceCommunicationProblem));
        _receiver.DisposeAsync().Returns(_ => throw new TimeoutException("close timed out"));
        IReceivedBatch batch = await Service().ReceiveAsync(Orders, SubQueueKind.Main, One, CancellationToken);

        await Should.NotThrowAsync(async () => await batch.DisposeAsync());

        await _receiver.Received(2).AbandonMessageAsync(Arg.Any<ServiceBusReceivedMessage>(),
            cancellationToken: Arg.Any<CancellationToken>());
        await _receiver.Received(1).DisposeAsync();
    }

    [Fact]
    public async Task A_receive_that_is_cancelled_closes_its_receiver()
    {
        _receiver.ReceiveMessagesAsync(Arg.Any<int>(), Arg.Any<TimeSpan?>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new OperationCanceledException());

        await Should.ThrowAsync<OperationCanceledException>(() =>
            Service().ReceiveAsync(Orders, SubQueueKind.Main, One, CancellationToken));

        await _receiver.Received(1).DisposeAsync();
    }

    [Fact]
    public async Task Receiving_again_keeps_the_locked_messages_clears_the_others_and_uses_the_same_receiver()
    {
        _receiver.ReceiveMessagesAsync(Arg.Any<int>(), Arg.Any<TimeSpan?>(), Arg.Any<CancellationToken>())
            .Returns([Message(1), Message(2)], [Message(3)]);
        await using IReceivedBatch batch = await Service().ReceiveAsync(Orders, SubQueueKind.Main, One,
            CancellationToken);
        await batch.CompleteAsync([1], CancellationToken);

        int added = await batch.ReceiveMoreAsync(One, CancellationToken);

        added.ShouldBe(1);
        batch.Messages.Select(message => (message.SequenceNumber, message.Status))
            .ShouldBe([(2, ReceivedStatus.Locked), (3, ReceivedStatus.Locked)]);
        _client.Received(1).CreateReceiver("orders", Arg.Any<ServiceBusReceiverOptions>());
    }

    [Fact]
    public async Task Receiving_again_is_refused_when_it_could_hold_more_than_100_locked_messages()
    {
        Hands([.. Enumerable.Range(1, 60).Select(index => Message(index))]);
        await using IReceivedBatch batch = await Service().ReceiveAsync(Orders, SubQueueKind.Main,
            new ReceiveOptions { MaxMessages = 60, MaxWait = TimeSpan.FromSeconds(1) }, CancellationToken);

        WriteRefusedException refused = await Should.ThrowAsync<WriteRefusedException>(() =>
            batch.ReceiveMoreAsync(new ReceiveOptions { MaxMessages = 41, MaxWait = TimeSpan.FromSeconds(1) },
                CancellationToken));

        refused.Reason.ShouldBe(WriteRefusal.InvalidReceiveOptions);
        refused.Message.ShouldContain("at most 40");
        batch.Messages.Count.ShouldBe(60);
        await _receiver.Received(1)
            .ReceiveMessagesAsync(Arg.Any<int>(), Arg.Any<TimeSpan?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Receive_is_refused_in_read_only_mode_and_with_invalid_options_before_a_receiver_exists()
    {
        WriteRefusedException readOnly = await Should.ThrowAsync<WriteRefusedException>(() =>
            Service(true).ReceiveAsync(Orders, SubQueueKind.Main, One, CancellationToken));
        WriteRefusedException invalid = await Should.ThrowAsync<WriteRefusedException>(() =>
            Service().ReceiveAsync(Orders, SubQueueKind.Main, One with { MaxMessages = 0 }, CancellationToken));

        (readOnly.Reason, invalid.Reason).ShouldBe((WriteRefusal.ReadOnly, WriteRefusal.InvalidReceiveOptions));
        _client.DidNotReceive().CreateReceiver(Arg.Any<string>(), Arg.Any<ServiceBusReceiverOptions>());
        await _entities.DidNotReceive().GetRequiresSessionAsync(Arg.Any<EntityAddress>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Calls_on_one_handle_do_not_overlap()
    {
        Hands(Message(1), Message(2));
        TaskCompletionSource firstStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _receiver.CompleteMessageAsync(Arg.Any<ServiceBusReceivedMessage>(), Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                firstStarted.TrySetResult();
                return release.Task;
            });
        await using IReceivedBatch batch = await Service().ReceiveAsync(Orders, SubQueueKind.Main, One,
            CancellationToken);

        Task<IReadOnlyList<SettleOutcome>> complete = batch.CompleteAsync([1], CancellationToken);
        await firstStarted.Task.WaitAsync(CancellationToken);
        Task<IReadOnlyList<SettleOutcome>> abandon = batch.AbandonAsync([2], CancellationToken);
        await Task.Delay(TimeSpan.FromMilliseconds(100), CancellationToken);
        bool abandonedWhileCompleting = _receiver.ReceivedCalls()
            .Any(call => call.GetMethodInfo().Name == nameof(ServiceBusReceiver.AbandonMessageAsync));
        release.SetResult();
        await complete;
        await abandon;

        abandonedWhileCompleting.ShouldBeFalse();
        batch.Messages.Select(message => message.Status)
            .ShouldBe([ReceivedStatus.Completed, ReceivedStatus.Abandoned]);
    }

    private void Hands(params ServiceBusReceivedMessage[] messages)
    {
        _receiver.ReceiveMessagesAsync(Arg.Any<int>(), Arg.Any<TimeSpan?>(), Arg.Any<CancellationToken>())
            .Returns(messages);
    }

    private MessageService Service(bool readOnly = false)
    {
        WriteGuard guard = new(Options.Create(TestOptions.Explorer(readOnly)), _entities);
        return new MessageService(_client, guard, _entities, NullLogger<MessageService>.Instance);
    }

    private static ServiceBusReceivedMessage Message(long sequenceNumber, DateTimeOffset? lockedUntil = null)
    {
        return ServiceBusModelFactory.ServiceBusReceivedMessage(
            body: BinaryData.FromString("{}"), messageId: $"order-{sequenceNumber}", sequenceNumber: sequenceNumber,
            lockedUntil: lockedUntil ?? DateTimeOffset.UtcNow.AddMinutes(1));
    }
}
