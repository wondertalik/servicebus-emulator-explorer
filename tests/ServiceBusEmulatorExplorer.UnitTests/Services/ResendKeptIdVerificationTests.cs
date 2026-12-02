using Azure.Messaging.ServiceBus;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using ServiceBusEmulatorExplorer.Models;
using ServiceBusEmulatorExplorer.Services;

namespace ServiceBusEmulatorExplorer.UnitTests.Services;

/// <summary>
/// Keeping the message ID on a queue with duplicate detection: the peeks that verify the copy can fail. The pass
/// must go on and keep the outcomes it already has.
/// </summary>
public sealed class ResendKeptIdVerificationTests
{
    private static readonly EntityAddress Orders = EntityAddress.ForQueue("orders");

    private readonly ServiceBusClient _client = Substitute.For<ServiceBusClient>();

    private readonly ServiceBusReceiver _dead = Substitute.For<ServiceBusReceiver>();

    private readonly IEntityService _entities = Substitute.For<IEntityService>();

    private readonly ServiceBusReceiver _main = Substitute.For<ServiceBusReceiver>();

    private readonly ServiceBusSender _sender = Substitute.For<ServiceBusSender>();

    private readonly ITestContextAccessor _testContextAccessor;

    // A bare [] after the first value would bind to Returns' params array instead of meaning "no messages".
    private static readonly IReadOnlyList<ServiceBusReceivedMessage> None = [];

    private readonly ServiceBusReceivedMessage _first = Dead(3, "order-a");

    private readonly ServiceBusReceivedMessage _second = Dead(4, "order-b");

    public ResendKeptIdVerificationTests(ITestContextAccessor testContextAccessor)
    {
        _testContextAccessor = testContextAccessor;
        _entities.GetResendTargetRequiresDuplicateDetectionAsync(Orders, Arg.Any<CancellationToken>()).Returns(true);
        _client.CreateReceiver("orders", Arg.Is<ServiceBusReceiverOptions>(o => o.SubQueue == SubQueue.DeadLetter))
            .Returns(_dead);
        _client.CreateReceiver("orders", Arg.Is<ServiceBusReceiverOptions>(o => o.SubQueue == SubQueue.None))
            .Returns(_main);
        _client.CreateSender("orders").Returns(_sender);
        _dead.PeekMessagesAsync(Arg.Any<int>(), null, Arg.Any<CancellationToken>()).Returns([_first, _second]);
        _dead.PeekMessagesAsync(Arg.Any<int>(), 5, Arg.Any<CancellationToken>()).Returns(None);
        _dead.ReceiveMessagesAsync(Arg.Any<int>(), Arg.Any<TimeSpan?>(), Arg.Any<CancellationToken>())
            .Returns([_first, _second], None);
    }

    [Fact]
    public async Task
        Resend_keeping_the_id_when_the_check_before_the_send_fails_sends_nothing_and_keeps_earlier_outcomes()
    {
        MainPeeks(
            () => None, // first message: before the send
            () => [Copy(100, "order-a")], // first message: after the send, the copy is there
            () => None, // ... end of that page
            () => throw new ServiceBusException("Peek failed",
                ServiceBusFailureReason.ServiceTimeout)); // second: before

        ResendSelection selection = await ResendAsync();

        selection.Result.Outcomes.Select(outcome => (outcome.SequenceNumber, outcome.Status))
            .ShouldBe([(3L, ResendStatus.Resent), (4L, ResendStatus.Failed)]);
        selection.Result.Outcomes[1].Error.ShouldNotBeNull().ShouldContain("could not be peeked");
        await _sender.Received(1).SendMessageAsync(Arg.Any<ServiceBusMessage>(), Arg.Any<CancellationToken>());
        await _dead.Received(1).CompleteMessageAsync(_first, Arg.Any<CancellationToken>());
        await _dead.DidNotReceive().CompleteMessageAsync(_second, Arg.Any<CancellationToken>());
        await _dead.Received(1)
            .AbandonMessageAsync(_second, Arg.Any<IDictionary<string, object>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Resend_keeping_the_id_when_the_check_after_the_send_fails_keeps_the_dead_letter_and_says_so()
    {
        MainPeeks(
            () => None,
            () => [Copy(100, "order-a")],
            () => None,
            () => None, // second message: before the send
            () => throw new OperationCanceledException("peek timed out")); // second: after the send

        ResendSelection selection = await ResendAsync();

        selection.Result.Outcomes.Select(outcome => (outcome.SequenceNumber, outcome.Status))
            .ShouldBe([(3L, ResendStatus.Resent), (4L, ResendStatus.ResentOriginalKept)]);
        selection.Result.Outcomes[1].Error.ShouldNotBeNull().ShouldContain("could not be verified");
        await _sender.Received(2).SendMessageAsync(Arg.Any<ServiceBusMessage>(), Arg.Any<CancellationToken>());
        await _dead.DidNotReceive().CompleteMessageAsync(_second, Arg.Any<CancellationToken>());
        await _dead.Received(1)
            .AbandonMessageAsync(_second, Arg.Any<IDictionary<string, object>>(), Arg.Any<CancellationToken>());
    }

    private void MainPeeks(params Func<IReadOnlyList<ServiceBusReceivedMessage>>[] answers)
    {
        Queue<Func<IReadOnlyList<ServiceBusReceivedMessage>>> queue = new(answers);
        _main.PeekMessagesAsync(Arg.Any<int>(), Arg.Any<long?>(), Arg.Any<CancellationToken>())
            .Returns(_ => queue.Count > 0 ? queue.Dequeue()() : None);
    }

    private Task<ResendSelection> ResendAsync()
    {
        WriteGuard guard = new(Options.Create(TestOptions.Explorer()), _entities);
        MessageService service = new(_client, guard, _entities, NullLogger<MessageService>.Instance);
        return service.ResendDeadLettersAsync(Orders, DeadLetterSelector.ByBodyField("k", "v"), true,
            MessageIdMode.Keep, _testContextAccessor.Current.CancellationToken);
    }

    private static ServiceBusReceivedMessage Dead(long sequenceNumber, string messageId)
    {
        return ServiceBusModelFactory.ServiceBusReceivedMessage(body: BinaryData.FromString("""{"k":"v"}"""),
            messageId: messageId, sequenceNumber: sequenceNumber);
    }

    private static ServiceBusReceivedMessage Copy(long sequenceNumber, string messageId)
    {
        return ServiceBusModelFactory.ServiceBusReceivedMessage(body: BinaryData.FromString("{}"),
            messageId: messageId, sequenceNumber: sequenceNumber);
    }
}
