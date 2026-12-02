using Azure.Messaging.ServiceBus;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using ServiceBusEmulatorExplorer.Models;
using ServiceBusEmulatorExplorer.Services;

namespace ServiceBusEmulatorExplorer.UnitTests.Services;

/// <summary>
/// After a cancelled receive, closing the receiver can time out on the emulator (the link drain). That must not
/// replace the result of a purge or re-send with an error.
/// </summary>
public sealed class ReceiverCloseTests
{
    private readonly ServiceBusClient _client = Substitute.For<ServiceBusClient>();

    private readonly IEntityService _entities = Substitute.For<IEntityService>();

    private readonly ServiceBusReceiver _receiver = Substitute.For<ServiceBusReceiver>();

    public ReceiverCloseTests()
    {
        _client.CreateReceiver("orders", Arg.Any<ServiceBusReceiverOptions>()).Returns(_receiver);
        _client.CreateSender("orders").Returns(Substitute.For<ServiceBusSender>());
        _receiver.ReceiveMessagesAsync(Arg.Any<int>(), Arg.Any<TimeSpan?>(), Arg.Any<CancellationToken>())
            .Returns<IReadOnlyList<ServiceBusReceivedMessage>>(_ => throw new OperationCanceledException());
        _receiver.DisposeAsync().Returns(ValueTask.FromException(
            new TimeoutException(
                "The operation did not complete within the allocated time 00:00:10 for object drain.")));
    }

    [Fact]
    public async Task Purge_cancelled_reports_its_result_even_when_closing_the_receiver_times_out()
    {
        using CancellationTokenSource cancelled = new();
        await cancelled.CancelAsync();

        PurgeResult result = await Service().PurgeAsync(EntityAddress.ForQueue("orders"), SubQueueKind.Main,
            cancelled.Token);

        result.ShouldBe(new PurgeResult(0, true));
    }

    [Fact]
    public async Task Resend_cancelled_reports_its_result_even_when_closing_the_receiver_times_out()
    {
        using CancellationTokenSource cancelled = new();
        await cancelled.CancelAsync();

        ResendResult result = await Service().ResendDeadLettersAsync(EntityAddress.ForQueue("orders"), [7],
            cancelled.Token);

        result.Cancelled.ShouldBeTrue();
        result.Outcomes.ShouldBe([new ResendOutcome(7, ResendStatus.NotProcessed)]);
    }

    private MessageService Service()
    {
        WriteGuard guard = new(Options.Create(TestOptions.Explorer()), _entities);
        return new MessageService(_client, guard, _entities, NullLogger<MessageService>.Instance);
    }
}
