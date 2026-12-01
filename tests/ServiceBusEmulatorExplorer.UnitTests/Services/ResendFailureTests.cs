using Azure.Messaging.ServiceBus;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using ServiceBusEmulatorExplorer.Configuration;
using ServiceBusEmulatorExplorer.Models;
using ServiceBusEmulatorExplorer.Services;

namespace ServiceBusEmulatorExplorer.UnitTests.Services;

/// <summary>
/// The emulator cannot be made to fail a send on demand, so the client is substituted here.
/// </summary>
public sealed class ResendFailureTests
{
    private readonly ServiceBusClient _client = Substitute.For<ServiceBusClient>();

    private readonly ServiceBusReceiver _receiver = Substitute.For<ServiceBusReceiver>();

    private readonly ServiceBusSender _sender = Substitute.For<ServiceBusSender>();

    private readonly ITestContextAccessor _testContextAccessor;

    public ResendFailureTests(ITestContextAccessor testContextAccessor)
    {
        _testContextAccessor = testContextAccessor;
        _client.CreateReceiver("orders", Arg.Any<ServiceBusReceiverOptions>()).Returns(_receiver);
        _client.CreateSender("orders").Returns(_sender);
    }

    [Fact]
    public async Task Resend_failed_send_keeps_the_dead_lettered_message_and_completes_nothing()
    {
        CancellationToken cancellationToken = _testContextAccessor.Current.CancellationToken;
        ServiceBusReceivedMessage failing = Received(7, "order-7");
        ServiceBusReceivedMessage fine = Received(8, "order-8");
        ReceiveReturns([failing, fine]);
        _sender.SendMessageAsync(Arg.Is<ServiceBusMessage>(m => m.MessageId == "order-7"), Arg.Any<CancellationToken>())
            .ThrowsAsync(new ServiceBusException("Quota exceeded", ServiceBusFailureReason.QuotaExceeded));

        ResendResult result =
            await Service().ResendDeadLettersAsync(EntityAddress.ForQueue("orders"), [7, 8], cancellationToken);

        result.Outcomes.Select(outcome => (outcome.SequenceNumber, outcome.Status))
            .ShouldBe([(7L, ResendStatus.Failed), (8L, ResendStatus.Resent)]);
        result.Outcomes[0].Error.ShouldNotBeNull().ShouldContain("Quota exceeded");
        await _receiver.DidNotReceive().CompleteMessageAsync(failing, Arg.Any<CancellationToken>());
        await _receiver.Received(1)
            .AbandonMessageAsync(failing, Arg.Any<IDictionary<string, object>>(), Arg.Any<CancellationToken>());
        await _receiver.Received(1).CompleteMessageAsync(fine, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Resend_completes_a_message_only_after_its_copy_was_sent()
    {
        CancellationToken cancellationToken = _testContextAccessor.Current.CancellationToken;
        ServiceBusReceivedMessage message = Received(3, "order-3");
        ReceiveReturns([message]);
        List<string> calls = [];
        _sender.SendMessageAsync(Arg.Any<ServiceBusMessage>(), Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask).AndDoes(_ => calls.Add("send"));
        _receiver.CompleteMessageAsync(message, Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask).AndDoes(_ => calls.Add("complete"));

        await Service().ResendDeadLettersAsync(EntityAddress.ForQueue("orders"), [3], cancellationToken);

        calls.ShouldBe(["send", "complete"]);
    }

    [Fact]
    public async Task Resend_copy_drops_the_dead_letter_reason_but_keeps_the_other_properties()
    {
        CancellationToken cancellationToken = _testContextAccessor.Current.CancellationToken;
        ReceiveReturns([Received(4, "order-4")]);
        ServiceBusMessage? sent = null;
        _sender.SendMessageAsync(Arg.Do<ServiceBusMessage>(m => sent = m), Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask);

        await Service().ResendDeadLettersAsync(EntityAddress.ForQueue("orders"), [4], cancellationToken);

        sent.ShouldNotBeNull();
        sent.MessageId.ShouldBe("order-4");
        sent.ApplicationProperties.Keys.ShouldBe(["priority"]);
    }

    [Fact]
    public async Task Resend_reports_a_failed_completion_after_a_sent_copy_and_goes_on_with_the_next_message()
    {
        CancellationToken cancellationToken = _testContextAccessor.Current.CancellationToken;
        ServiceBusReceivedMessage lockLost = Received(5, "order-5");
        ServiceBusReceivedMessage next = Received(6, "order-6");
        ReceiveReturns([lockLost, next]);
        _receiver.CompleteMessageAsync(lockLost, Arg.Any<CancellationToken>())
            .ThrowsAsync(new ServiceBusException("The lock supplied is invalid",
                ServiceBusFailureReason.MessageLockLost));

        ResendResult result =
            await Service().ResendDeadLettersAsync(EntityAddress.ForQueue("orders"), [5, 6], cancellationToken);

        result.Outcomes.Select(outcome => (outcome.SequenceNumber, outcome.Status))
            .ShouldBe([(5L, ResendStatus.ResentOriginalKept), (6L, ResendStatus.Resent)]);
        result.Outcomes[0].Error.ShouldNotBeNull().ShouldContain("The lock supplied is invalid");
        result.Resent.ShouldBe(2);
        result.AllResent.ShouldBeFalse();
        result.Cancelled.ShouldBeFalse();
        await _sender.Received(2).SendMessageAsync(Arg.Any<ServiceBusMessage>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task
        Resend_cancelled_during_the_first_send_completes_that_message_and_reports_the_rest_as_not_processed()
    {
        using CancellationTokenSource leaving = CancellationTokenSource.CreateLinkedTokenSource(
            _testContextAccessor.Current.CancellationToken);
        ServiceBusReceivedMessage first = Received(1, "order-1");
        ServiceBusReceivedMessage other = Received(2, "order-2");
        ServiceBusReceivedMessage second = Received(3, "order-3");
        ServiceBusReceivedMessage third = Received(4, "order-4");
        ReceiveReturns([first, other, second, third]);
        _sender.SendMessageAsync(Arg.Is<ServiceBusMessage>(m => m.MessageId == "order-1"), Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask)
            // The callback only runs inside the awaited re-send below, before `leaving` is disposed.
            // ReSharper disable once AccessToDisposedClosure
            .AndDoes(_ => leaving.Cancel());

        ResendResult result =
            await Service().ResendDeadLettersAsync(EntityAddress.ForQueue("orders"), [1, 3, 4], leaving.Token);

        result.Cancelled.ShouldBeTrue();
        result.Outcomes.Select(outcome => (outcome.SequenceNumber, outcome.Status)).ShouldBe(
            [(1L, ResendStatus.Resent), (3L, ResendStatus.NotProcessed), (4L, ResendStatus.NotProcessed)]);
        await _receiver.Received(1).CompleteMessageAsync(first,
            Arg.Is<CancellationToken>(token => !token.IsCancellationRequested));
        await _sender.Received(1).SendMessageAsync(Arg.Any<ServiceBusMessage>(), Arg.Any<CancellationToken>());
        foreach (ServiceBusReceivedMessage released in new[] { other, second, third })
        {
            await _receiver.Received(1).AbandonMessageAsync(released, Arg.Any<IDictionary<string, object>>(),
                Arg.Any<CancellationToken>());
        }
    }

    private void ReceiveReturns(IReadOnlyList<ServiceBusReceivedMessage> batch)
    {
        _receiver.ReceiveMessagesAsync(Arg.Any<int>(), Arg.Any<TimeSpan?>(), Arg.Any<CancellationToken>())
            .Returns(batch, Array.Empty<ServiceBusReceivedMessage>());
        _receiver.PeekMessagesAsync(Arg.Any<int>(), Arg.Any<long?>(), Arg.Any<CancellationToken>())
            .Returns([]);
    }

    private MessageService Service()
    {
        IEntityService entities = Substitute.For<IEntityService>();
        WriteGuard guard =
            new(Options.Create(new ExplorerOptions { HttpPort = 8080, ReadOnly = false, RefreshSeconds = 5 }),
                entities);
        return new MessageService(_client, guard, NullLogger<MessageService>.Instance);
    }

    private static ServiceBusReceivedMessage Received(long sequenceNumber, string messageId)
    {
        return ServiceBusModelFactory.ServiceBusReceivedMessage(
            body: BinaryData.FromString("{}"),
            messageId: messageId,
            sequenceNumber: sequenceNumber,
            deliveryCount: 1,
            properties: new Dictionary<string, object>
            {
                ["priority"] = "high",
                ["DeadLetterReason"] = "validation-failed",
                ["DeadLetterErrorDescription"] = "bad"
            });
    }
}
