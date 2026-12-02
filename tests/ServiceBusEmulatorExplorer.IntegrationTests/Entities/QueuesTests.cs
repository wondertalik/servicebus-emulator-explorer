using Azure.Messaging.ServiceBus;
using Bogus;
using Microsoft.Extensions.DependencyInjection;
using ServiceBusEmulatorExplorer.IntegrationTests.Fixtures;
using ServiceBusEmulatorExplorer.Models;
using ServiceBusEmulatorExplorer.Services;

namespace ServiceBusEmulatorExplorer.IntegrationTests.Entities;

[Collection(EmulatorCollection.Name)]
public sealed class QueuesTests(EmulatorFixture fixture, ITestContextAccessor testContextAccessor)
{
    private readonly Faker _faker = new() { Random = new Randomizer(1301) };

    private IEntityService Entities => fixture.Factory.Services.GetRequiredService<IEntityService>();

    private IMessageService Messages => fixture.Factory.Services.GetRequiredService<IMessageService>();

    [Fact]
    public async Task Queues_list_every_configured_queue_with_its_properties()
    {
        CancellationToken cancellationToken = testContextAccessor.Current.CancellationToken;

        IReadOnlyList<QueueSummary> queues = await Entities.GetQueuesAsync(cancellationToken);

        queues.Select(queue => queue.Name).Order().ShouldBe(EmulatorConfig.QueueNames.Order());
        QueueSummary sessions = queues.Single(queue => queue.Name == "queues-sessions");
        sessions.RequiresSession.ShouldBeTrue();
        sessions.Status.ShouldBe("Active");
        sessions.MaxSizeInMegabytes.ShouldBeGreaterThan(0);
        queues.Single(queue => queue.Name == "queues-counts").RequiresSession.ShouldBeFalse();
    }

    [Fact]
    public async Task Queues_counts_match_the_messages_sent_by_the_test()
    {
        CancellationToken cancellationToken = testContextAccessor.Current.CancellationToken;
        await using ServiceBusSender sender = fixture.Client.CreateSender("queues-counts");
        await sender.SendMessagesAsync(Enumerable.Range(0, 4).Select(_ => Message()), cancellationToken);
        for (int i = 0; i < 2; i++)
        {
            await sender.ScheduleMessageAsync(Message(), DateTimeOffset.UtcNow.AddMinutes(30), cancellationToken);
        }

        await using ServiceBusReceiver receiver = fixture.Client.CreateReceiver("queues-counts");
        ServiceBusReceivedMessage received =
            await receiver.ReceiveMessageAsync(EmulatorFixture.ReceiveWait, cancellationToken);
        await receiver.DeadLetterMessageAsync(received, "test-reason", cancellationToken: cancellationToken);

        MessageCounts counts = await Messages.CountAsync(EntityAddress.ForQueue("queues-counts"), cancellationToken);

        counts.Active.ShouldBe(new MessageCount(3, false));
        counts.Scheduled.ShouldBe(new MessageCount(2, false));
        counts.DeadLetter.ShouldBe(new MessageCount(1, false));
        counts.Total.ToString().ShouldBe("6");
    }

    [Fact]
    public async Task Queues_counts_work_on_a_session_queue_without_a_session()
    {
        CancellationToken cancellationToken = testContextAccessor.Current.CancellationToken;
        await using ServiceBusSender sender = fixture.Client.CreateSender("queues-sessions");
        await sender.SendMessagesAsync(
            [Message("session-a"), Message("session-a"), Message("session-b")],
            cancellationToken);

        MessageCounts counts = await Messages.CountAsync(EntityAddress.ForQueue("queues-sessions"), cancellationToken);
        MessageCounts again = await Messages.CountAsync(EntityAddress.ForQueue("queues-sessions"), cancellationToken);

        counts.Active.ShouldBe(new MessageCount(3, false));
        counts.DeadLetter.ShouldBe(MessageCount.Zero);
        again.ShouldBe(counts);
    }

    private ServiceBusMessage Message(string? sessionId = null)
    {
        return new ServiceBusMessage(_faker.Lorem.Sentence()) { SessionId = sessionId };
    }
}
