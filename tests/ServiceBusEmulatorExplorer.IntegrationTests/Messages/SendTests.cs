using Azure.Messaging.ServiceBus;
using Microsoft.Extensions.DependencyInjection;
using ServiceBusEmulatorExplorer.IntegrationTests.Fixtures;
using ServiceBusEmulatorExplorer.Models;
using ServiceBusEmulatorExplorer.Services;

namespace ServiceBusEmulatorExplorer.IntegrationTests.Messages;

[Collection(EmulatorCollection.Name)]
public sealed class SendTests(EmulatorFixture fixture, ITestContextAccessor testContextAccessor)
{
    private IMessageService Messages => fixture.Factory.Services.GetRequiredService<IMessageService>();

    [Fact]
    public async Task Send_delivers_body_and_every_property()
    {
        CancellationToken cancellationToken = testContextAccessor.Current.CancellationToken;
        OutgoingMessage message = new()
        {
            Body = """{"orderId":42,"note":"Zoë"}""",
            ContentType = "application/json",
            Subject = "order-created",
            MessageId = "send-full-1",
            CorrelationId = "send-full-correlation",
            ReplyTo = "send-full-replies",
            To = "send-full-billing",
            ReplyToSessionId = "send-full-reply-session",
            ApplicationProperties = new Dictionary<string, object>
            {
                ["priority"] = "high",
                ["attempt"] = 3L,
                ["ratio"] = 0.5d,
                ["urgent"] = true,
                ["due"] = new DateTimeOffset(2026, 12, 13, 10, 0, 0, TimeSpan.Zero)
            },
            TimeToLive = TimeSpan.FromMinutes(30)
        };

        await Messages.SendAsync(SendTarget.Queue("send-full"), message, cancellationToken);

        MessageDetail detail = await PeekOnlyAsync(EntityAddress.ForQueue("send-full"), cancellationToken);
        detail.Body.ToString().ShouldBe(message.Body);
        detail.ContentType.ShouldBe("application/json");
        detail.Subject.ShouldBe("order-created");
        detail.MessageId.ShouldBe("send-full-1");
        detail.CorrelationId.ShouldBe("send-full-correlation");
        detail.ReplyTo.ShouldBe("send-full-replies");
        detail.To.ShouldBe("send-full-billing");
        await using ServiceBusReceiver receiver = fixture.Client.CreateReceiver("send-full");
        ServiceBusReceivedMessage raw = (await receiver.PeekMessageAsync(detail.SequenceNumber, cancellationToken))!;
        raw.ReplyToSessionId.ShouldBe("send-full-reply-session");
        // Each value arrives with its own type, not as text.
        raw.ApplicationProperties["attempt"].ShouldBeOfType<long>().ShouldBe(3L);
        raw.ApplicationProperties["ratio"].ShouldBeOfType<double>().ShouldBe(0.5d);
        raw.ApplicationProperties["urgent"].ShouldBeOfType<bool>().ShouldBeTrue();
        raw.ApplicationProperties["due"].ShouldBe(new DateTimeOffset(2026, 12, 13, 10, 0, 0, TimeSpan.Zero));
        detail.ApplicationProperties["priority"].ShouldBe("high");
        detail.TimeToLive.ShouldBe(TimeSpan.FromMinutes(30));
        detail.State.ShouldBe("Active");
    }

    [Fact]
    public async Task Send_with_a_time_schedules_the_message()
    {
        CancellationToken cancellationToken = testContextAccessor.Current.CancellationToken;
        DateTimeOffset at = DateTimeOffset.UtcNow.AddMinutes(30);

        await Messages.SendAsync(
            SendTarget.Queue("send-scheduled"),
            new OutgoingMessage
            {
                Body = "later", ContentType = "text/plain", MessageId = "send-scheduled-1", ScheduledEnqueueTime = at
            },
            cancellationToken);

        MessageDetail detail = await PeekOnlyAsync(EntityAddress.ForQueue("send-scheduled"), cancellationToken);
        detail.State.ShouldBe("Scheduled");
        detail.ScheduledEnqueueTime.ShouldBe(at, TimeSpan.FromSeconds(1));
    }

    [Fact]
    public async Task Send_to_a_topic_reaches_its_subscription()
    {
        CancellationToken cancellationToken = testContextAccessor.Current.CancellationToken;

        await Messages.SendAsync(
            SendTarget.Topic("send-topic"),
            new OutgoingMessage { Body = """{"event":1}""", MessageId = "send-topic-1" },
            cancellationToken);

        // The emulator hands a topic message to its subscriptions asynchronously.
        EntityAddress subscription = EntityAddress.ForSubscription("send-topic", "send-subscription");
        DateTime deadline = DateTime.UtcNow.AddSeconds(15);
        IReadOnlyList<MessageSummary> peeked = [];
        while (peeked.Count == 0 && DateTime.UtcNow < deadline)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(250), cancellationToken);
            peeked = await Messages.PeekAsync(subscription, SubQueueKind.Main, null, 10, cancellationToken);
        }

        peeked.ShouldHaveSingleItem().MessageId.ShouldBe("send-topic-1");
    }

    [Fact]
    public async Task Send_to_a_session_queue_needs_a_session_id()
    {
        CancellationToken cancellationToken = testContextAccessor.Current.CancellationToken;
        SendTarget target = SendTarget.Queue("send-sessions");

        WriteRefusedException refused = await Should.ThrowAsync<WriteRefusedException>(() =>
            Messages.SendAsync(target, new OutgoingMessage { Body = "{}", MessageId = "send-sessions-0" },
                cancellationToken));
        await Messages.SendAsync(target,
            new OutgoingMessage { Body = "{}", MessageId = "send-sessions-1", SessionId = "cart-1" },
            cancellationToken);

        refused.Reason.ShouldBe(WriteRefusal.SessionIdRequired);
        MessageDetail detail = await PeekOnlyAsync(EntityAddress.ForQueue("send-sessions"), cancellationToken);
        detail.MessageId.ShouldBe("send-sessions-1");
        detail.SessionId.ShouldBe("cart-1");
    }

    [Fact]
    public async Task Send_refuses_what_the_emulator_would_reject_before_calling_it()
    {
        CancellationToken cancellationToken = testContextAccessor.Current.CancellationToken;
        SendTarget target = SendTarget.Queue("send-limits");
        // 131,073 characters, but 262,146 bytes as UTF-8: the limit is about bytes.
        string tooLarge = new('é', 131_073);

        WriteRefusedException size = await Should.ThrowAsync<WriteRefusedException>(() =>
            Messages.SendAsync(target, new OutgoingMessage { Body = tooLarge, ContentType = "text/plain" },
                cancellationToken));
        WriteRefusedException timeToLive = await Should.ThrowAsync<WriteRefusedException>(() =>
            Messages.SendAsync(target, new OutgoingMessage { Body = "{}", TimeToLive = TimeSpan.FromHours(2) },
                cancellationToken));
        WriteRefusedException json = await Should.ThrowAsync<WriteRefusedException>(() =>
            Messages.SendAsync(target, new OutgoingMessage { Body = "{not json", ContentType = "application/json" },
                cancellationToken));

        size.Reason.ShouldBe(WriteRefusal.TooLarge);
        timeToLive.Reason.ShouldBe(WriteRefusal.InvalidTimeToLive);
        json.Reason.ShouldBe(WriteRefusal.InvalidJson);
        (await Messages.PeekAsync(EntityAddress.ForQueue("send-limits"), SubQueueKind.Main, null, 10,
            cancellationToken)).ShouldBeEmpty();
    }

    private async Task<MessageDetail> PeekOnlyAsync(EntityAddress entity, CancellationToken cancellationToken)
    {
        MessageSummary summary = (await Messages.PeekAsync(entity, SubQueueKind.Main, null, 10, cancellationToken))
            .ShouldHaveSingleItem();
        return (await Messages.GetDetailAsync(entity, SubQueueKind.Main, summary.SequenceNumber, cancellationToken))!;
    }
}
