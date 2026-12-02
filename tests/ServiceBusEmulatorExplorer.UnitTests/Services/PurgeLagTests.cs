using Azure.Messaging.ServiceBus;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using ServiceBusEmulatorExplorer.Configuration;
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

    // A bare [] after the first value would bind to Returns' params array instead of meaning "no messages".
    private static readonly IReadOnlyList<ServiceBusReceivedMessage> None = [];

    private MessageService Service()
    {
        IEntityService entities = Substitute.For<IEntityService>();
        WriteGuard guard = new(
            Options.Create(new ExplorerOptions { HttpPort = 8080, ReadOnly = false, RefreshSeconds = 5 }),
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
