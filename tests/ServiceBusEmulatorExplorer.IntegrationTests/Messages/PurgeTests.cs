using Azure.Messaging.ServiceBus;
using Microsoft.Extensions.DependencyInjection;
using ServiceBusEmulatorExplorer.IntegrationTests.Fixtures;
using ServiceBusEmulatorExplorer.Models;
using ServiceBusEmulatorExplorer.Services;

namespace ServiceBusEmulatorExplorer.IntegrationTests.Messages;

[Collection(EmulatorCollection.Name)]
public sealed class PurgeTests(EmulatorFixture fixture, ITestContextAccessor testContextAccessor)
{
    private IMessageService Messages => fixture.Factory.Services.GetRequiredService<IMessageService>();

    [Fact]
    public async Task Purge_removes_120_active_messages_and_leaves_the_dead_letter_queue()
    {
        CancellationToken cancellationToken = testContextAccessor.Current.CancellationToken;
        await SendAsync("purge-main", "purge-main", 122, cancellationToken);
        await DeadLetterAsync("purge-main", 2, cancellationToken);
        EntityAddress queue = EntityAddress.ForQueue("purge-main");

        PurgeResult result = await Messages.PurgeAsync(queue, SubQueueKind.Main, cancellationToken);

        result.ShouldBe(new PurgeResult(120, false));
        MessageCounts counts = await Messages.CountAsync(queue, cancellationToken);
        counts.Active.Value.ShouldBe(0);
        counts.DeadLetter.Value.ShouldBe(2);
    }

    [Fact]
    public async Task Purge_of_the_dead_letter_queue_leaves_the_active_messages()
    {
        CancellationToken cancellationToken = testContextAccessor.Current.CancellationToken;
        await SendAsync("purge-dead-letter", "purge-dead-letter", 7, cancellationToken);
        await DeadLetterAsync("purge-dead-letter", 4, cancellationToken);
        EntityAddress queue = EntityAddress.ForQueue("purge-dead-letter");

        PurgeResult result = await Messages.PurgeAsync(queue, SubQueueKind.DeadLetter, cancellationToken);

        result.ShouldBe(new PurgeResult(4, false));
        MessageCounts counts = await Messages.CountAsync(queue, cancellationToken);
        counts.Active.Value.ShouldBe(3);
        counts.DeadLetter.Value.ShouldBe(0);
    }

    [Fact]
    public async Task Purge_cancelled_midway_reports_what_was_removed_and_loses_nothing()
    {
        CancellationToken testCancellation = testContextAccessor.Current.CancellationToken;
        await SendAsync("purge-cancel", "purge-cancel", 300, testCancellation);
        EntityAddress queue = EntityAddress.ForQueue("purge-cancel");
        using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(testCancellation);
        cancel.CancelAfter(TimeSpan.FromMilliseconds(400));

        PurgeResult result = await Messages.PurgeAsync(queue, SubQueueKind.Main, cancel.Token);

        result.Removed.ShouldBeInRange(0, 300);
        (result.Cancelled || result.Removed == 300).ShouldBeTrue();
        // Messages received but not completed when it stopped come back once their lock is released or expires.
        (await Messages.CountAsync(queue, testCancellation)).Active.Value.ShouldBe(300 - result.Removed);
    }

    [Fact]
    public async Task Purge_is_refused_on_a_session_queue()
    {
        CancellationToken cancellationToken = testContextAccessor.Current.CancellationToken;

        WriteRefusedException refused = await Should.ThrowAsync<WriteRefusedException>(() =>
            Messages.PurgeAsync(EntityAddress.ForQueue("purge-sessions"), SubQueueKind.Main, cancellationToken));

        refused.Reason.ShouldBe(WriteRefusal.SessionEntity);
    }

    private async Task SendAsync(string queue, string idPrefix, int count, CancellationToken cancellationToken)
    {
        await using ServiceBusSender sender = fixture.Client.CreateSender(queue);
        foreach (ServiceBusMessage[] chunk in Enumerable.Range(1, count)
                     .Select(i => new ServiceBusMessage($"message {i}") { MessageId = $"{idPrefix}-{i}" })
                     .Chunk(50))
        {
            await sender.SendMessagesAsync(chunk, cancellationToken);
        }
    }

    private async Task DeadLetterAsync(string queue, int count, CancellationToken cancellationToken)
    {
        await using ServiceBusReceiver receiver = fixture.Client.CreateReceiver(queue);
        for (int i = 0; i < count; i++)
        {
            ServiceBusReceivedMessage received =
                await receiver.ReceiveMessageAsync(EmulatorFixture.ReceiveWait, cancellationToken);
            await receiver.DeadLetterMessageAsync(received, "test-reason", cancellationToken: cancellationToken);
        }
    }
}
