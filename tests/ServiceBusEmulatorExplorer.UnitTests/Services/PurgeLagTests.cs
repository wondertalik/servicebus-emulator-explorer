using Azure.Messaging.ServiceBus;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using ServiceBusEmulatorExplorer.Models;
using ServiceBusEmulatorExplorer.Services;

namespace ServiceBusEmulatorExplorer.UnitTests.Services;

/// <summary>
/// The emulator can answer a receive with nothing while messages remain; purge must not take that as empty.
/// </summary>
public sealed class PurgeLagTests
{
    private readonly ServiceBusClient _client = Substitute.For<ServiceBusClient>();

    private readonly ServiceBusReceiver _receiver = Substitute.For<ServiceBusReceiver>();

    private readonly ServiceBusReceiver _peeker = Substitute.For<ServiceBusReceiver>();

    private readonly ITestContextAccessor _testContextAccessor;

    public PurgeLagTests(ITestContextAccessor testContextAccessor)
    {
        _testContextAccessor = testContextAccessor;
        _client.CreateReceiver("orders", Arg.Any<ServiceBusReceiverOptions>()).Returns(_receiver, _peeker, _peeker);
    }

    [Fact]
    public async Task Purge_goes_on_after_an_empty_receive_while_a_peek_still_finds_messages()
    {
        CancellationToken cancellationToken = _testContextAccessor.Current.CancellationToken;
        ServiceBusReceivedMessage[] first = Messages(1, 100);
        ServiceBusReceivedMessage[] rest = Messages(101, 20);
        _receiver.ReceiveMessagesAsync(Arg.Any<int>(), Arg.Any<TimeSpan?>(), Arg.Any<CancellationToken>())
            .Returns(first, None, rest, None);
        _peeker.PeekMessagesAsync(Arg.Any<int>(), Arg.Any<long?>(), Arg.Any<CancellationToken>())
            .Returns(rest, None, None);

        PurgeResult result =
            await Service().PurgeAsync(EntityAddress.ForQueue("orders"), SubQueueKind.Main, cancellationToken);

        result.ShouldBe(new PurgeResult(120, false));
        await _receiver.Received(120)
            .CompleteMessageAsync(Arg.Any<ServiceBusReceivedMessage>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Purge_stops_when_only_scheduled_messages_remain()
    {
        CancellationToken cancellationToken = _testContextAccessor.Current.CancellationToken;
        _receiver.ReceiveMessagesAsync(Arg.Any<int>(), Arg.Any<TimeSpan?>(), Arg.Any<CancellationToken>())
            .Returns(Messages(1, 3), None);
        ServiceBusReceivedMessage scheduled = ServiceBusModelFactory.ServiceBusReceivedMessage(
            body: BinaryData.FromString("{}"), messageId: "later", sequenceNumber: 50,
            serviceBusMessageState: ServiceBusMessageState.Scheduled);
        _peeker.PeekMessagesAsync(Arg.Any<int>(), Arg.Any<long?>(), Arg.Any<CancellationToken>())
            .Returns([scheduled], None);

        PurgeResult result =
            await Service().PurgeAsync(EntityAddress.ForQueue("orders"), SubQueueKind.Main, cancellationToken);

        result.ShouldBe(new PurgeResult(3, false));
    }

    [Fact]
    public async Task Purge_stopped_by_a_failing_receive_reports_what_it_removed()
    {
        CancellationToken cancellationToken = _testContextAccessor.Current.CancellationToken;
        int receives = 0;
        _receiver.ReceiveMessagesAsync(Arg.Any<int>(), Arg.Any<TimeSpan?>(), Arg.Any<CancellationToken>())
            .Returns(_ => ++receives == 1
                ? Messages(1, 100)
                : throw new ServiceBusException("Connection lost",
                    ServiceBusFailureReason.ServiceCommunicationProblem));

        PurgeResult result =
            await Service().PurgeAsync(EntityAddress.ForQueue("orders"), SubQueueKind.Main, cancellationToken);

        result.Removed.ShouldBe(100);
        (result.Cancelled, result.Incomplete).ShouldBe((false, false));
        result.Error.ShouldNotBeNull().ShouldContain("Connection lost");
    }

    [Fact]
    public async Task Purge_stopped_by_a_failing_completion_reports_what_it_removed()
    {
        CancellationToken cancellationToken = _testContextAccessor.Current.CancellationToken;
        ServiceBusReceivedMessage[] batch = Messages(1, 100);
        _receiver.ReceiveMessagesAsync(Arg.Any<int>(), Arg.Any<TimeSpan?>(), Arg.Any<CancellationToken>())
            .Returns(batch, None);
        _receiver.CompleteMessageAsync(batch[40], Arg.Any<CancellationToken>())
            .ThrowsAsync(new ServiceBusException("The lock supplied is invalid",
                ServiceBusFailureReason.MessageLockLost));

        PurgeResult result =
            await Service().PurgeAsync(EntityAddress.ForQueue("orders"), SubQueueKind.Main, cancellationToken);

        result.Removed.ShouldBe(40);
        result.Error.ShouldNotBeNull().ShouldContain("The lock supplied is invalid");
    }

    [Fact]
    public async Task Purge_that_fails_before_anything_was_removed_still_throws()
    {
        CancellationToken cancellationToken = _testContextAccessor.Current.CancellationToken;
        _receiver.ReceiveMessagesAsync(Arg.Any<int>(), Arg.Any<TimeSpan?>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new ServiceBusException("No such queue", ServiceBusFailureReason.MessagingEntityNotFound));

        await Should.ThrowAsync<ServiceBusException>(() =>
            Service().PurgeAsync(EntityAddress.ForQueue("orders"), SubQueueKind.Main, cancellationToken));
    }

    // A bare [] after the first value would bind to Returns' params array instead of meaning "no messages".
    private static readonly IReadOnlyList<ServiceBusReceivedMessage> None = [];

    private MessageService Service()
    {
        IEntityService entities = Substitute.For<IEntityService>();
        WriteGuard guard = new(
            Options.Create(TestOptions.Explorer()),
            entities);
        return new MessageService(_client, guard, entities, NullLogger<MessageService>.Instance);
    }

    private static ServiceBusReceivedMessage[] Messages(long first, int count)
    {
        return Enumerable.Range(0, count)
            .Select(i => ServiceBusModelFactory.ServiceBusReceivedMessage(
                body: BinaryData.FromString("{}"), messageId: $"order-{first + i}", sequenceNumber: first + i))
            .ToArray();
    }
}
