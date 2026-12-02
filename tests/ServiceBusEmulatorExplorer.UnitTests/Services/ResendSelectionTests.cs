using Azure.Messaging.ServiceBus;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using ServiceBusEmulatorExplorer.Models;
using ServiceBusEmulatorExplorer.Services;

namespace ServiceBusEmulatorExplorer.UnitTests.Services;

/// <summary>
/// Re-send by selector: matches are found by peeking, and nothing is received when nothing is to be re-sent.
/// </summary>
public sealed class ResendSelectionTests
{
    private static readonly EntityAddress Orders = EntityAddress.ForQueue("orders");

    private readonly ServiceBusClient _client = Substitute.For<ServiceBusClient>();

    private readonly IEntityService _entities = Substitute.For<IEntityService>();

    private readonly ServiceBusReceiver _receiver = Substitute.For<ServiceBusReceiver>();

    private readonly ITestContextAccessor _testContextAccessor;

    // A bare [] after the first value would bind to Returns' params array instead of meaning "no messages".
    private static readonly IReadOnlyList<ServiceBusReceivedMessage> None = [];

    public ResendSelectionTests(ITestContextAccessor testContextAccessor)
    {
        _testContextAccessor = testContextAccessor;
        _client.CreateReceiver("orders", Arg.Any<ServiceBusReceiverOptions>()).Returns(_receiver);
        _client.CreateSender("orders").Returns(Substitute.For<ServiceBusSender>());
        _receiver.PeekMessagesAsync(Arg.Any<int>(), null, Arg.Any<CancellationToken>())
            .Returns([Dead(3, "a", "x"), Dead(4, "b", "y"), Dead(5, "c", "y")]);
        _receiver.PeekMessagesAsync(Arg.Any<int>(), 6, Arg.Any<CancellationToken>()).Returns(None);
    }

    [Fact]
    public async Task Resend_by_selector_with_no_match_scans_and_receives_nothing()
    {
        ResendSelection selection = await Service().ResendDeadLettersAsync(Orders,
            DeadLetterSelector.ByMessageId("none"), false, _testContextAccessor.Current.CancellationToken);

        (selection.Scanned, selection.Matches.Count, selection.Result.Outcomes.Count).ShouldBe((3, 0, 0));
        await _receiver.DidNotReceiveWithAnyArgs().ReceiveMessagesAsync(0, null, CancellationToken.None);
    }

    [Fact]
    public async Task Resend_by_selector_with_several_matches_and_no_allMatches_lists_them_and_receives_nothing()
    {
        ResendSelection selection = await Service().ResendDeadLettersAsync(Orders,
            DeadLetterSelector.ByBodyField("k", "y"), false, _testContextAccessor.Current.CancellationToken);

        selection.Matches.ShouldBe([4L, 5L]);
        selection.MessageIds.ShouldBe(new Dictionary<long, string> { [4] = "b", [5] = "c" });
        selection.Result.Outcomes.ShouldBeEmpty();
        await _receiver.DidNotReceiveWithAnyArgs().ReceiveMessagesAsync(0, null, CancellationToken.None);
    }

    private MessageService Service()
    {
        WriteGuard guard = new(Options.Create(TestOptions.Explorer()), _entities);
        return new MessageService(_client, guard, _entities, NullLogger<MessageService>.Instance);
    }

    private static ServiceBusReceivedMessage Dead(long sequenceNumber, string messageId, string value)
    {
        return ServiceBusModelFactory.ServiceBusReceivedMessage(body: BinaryData.FromString($$"""{"k":"{{value}}"}"""),
            messageId: messageId, sequenceNumber: sequenceNumber);
    }
}
