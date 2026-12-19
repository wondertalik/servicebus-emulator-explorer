using Azure.Messaging.ServiceBus;
using Bogus;
using Microsoft.Extensions.DependencyInjection;
using ServiceBusEmulatorExplorer.IntegrationTests.Fixtures;
using ServiceBusEmulatorExplorer.Models;
using ServiceBusEmulatorExplorer.Services;

namespace ServiceBusEmulatorExplorer.IntegrationTests.Messages;

[Collection(EmulatorCollection.Name)]
public sealed class MessageDetailTests(EmulatorFixture fixture, ITestContextAccessor testContextAccessor)
{
    private readonly Faker _faker = new() { Random = new Randomizer(1901) };

    private IMessageService Messages => fixture.Factory.Services.GetRequiredService<IMessageService>();

    [Fact]
    public async Task MessageDetail_round_trips_properties_and_the_dead_letter_reason()
    {
        CancellationToken cancellationToken = testContextAccessor.Current.CancellationToken;
        string body = $$"""{"orderId":"{{_faker.Random.Guid()}}","total":{{_faker.Random.Int(1, 999)}}}""";
        ServiceBusMessage message = new(body)
        {
            MessageId = _faker.Random.Guid().ToString(),
            CorrelationId = _faker.Random.Guid().ToString(),
            ContentType = "application/json",
            Subject = "order-created",
            ApplicationProperties = { ["priority"] = "high", ["attempt"] = 2 }
        };
        await using ServiceBusSender sender = fixture.Client.CreateSender("detail-dlq");
        await sender.SendMessageAsync(message, cancellationToken);
        await using ServiceBusReceiver receiver = fixture.Client.CreateReceiver("detail-dlq");
        ServiceBusReceivedMessage received =
            await receiver.ReceiveMessageAsync(EmulatorFixture.ReceiveWait, cancellationToken);
        await receiver.DeadLetterMessageAsync(received, "validation-failed", "total must be positive",
            cancellationToken);

        MessageDetail? detail = await Messages.GetDetailAsync(
            EntityAddress.ForQueue("detail-dlq"), SubQueueKind.DeadLetter, received.SequenceNumber, cancellationToken);

        detail.ShouldNotBeNull();
        detail.MessageId.ShouldBe(message.MessageId);
        detail.CorrelationId.ShouldBe(message.CorrelationId);
        detail.ContentType.ShouldBe("application/json");
        detail.Subject.ShouldBe("order-created");
        detail.Body.ToString().ShouldBe(body);
        detail.ApplicationProperties.ShouldContainKeyAndValue("priority", "high");
        detail.ApplicationProperties.ShouldContainKeyAndValue("attempt", "2");
        detail.DeadLetterReason.ShouldBe("validation-failed");
        detail.DeadLetterErrorDescription.ShouldBe("total must be positive");
    }

    [Fact]
    public async Task MessageDetail_of_an_unknown_sequence_number_is_null()
    {
        CancellationToken cancellationToken = testContextAccessor.Current.CancellationToken;

        MessageDetail? detail = await Messages.GetDetailAsync(
            EntityAddress.ForQueue("detail-dlq"), SubQueueKind.Main, long.MaxValue - 1, cancellationToken);

        detail.ShouldBeNull();
    }

    [Fact]
    public async Task MessageDetail_shows_the_expiry_reason_once_the_emulator_dead_letters_an_expired_message()
    {
        CancellationToken cancellationToken = testContextAccessor.Current.CancellationToken;
        ServiceBusMessage message = new(_faker.Lorem.Sentence()) { MessageId = _faker.Random.Guid().ToString() };
        await using ServiceBusSender sender = fixture.Client.CreateSender("detail-expiring");
        await sender.SendMessageAsync(message, cancellationToken);
        EntityAddress queue = EntityAddress.ForQueue("detail-expiring");

        // The emulator moves expired messages in a sweep that runs about every 30-40 seconds; on a busy
        // runner it has taken more than two minutes.
        MessageSummary? expired = null;
        DateTime deadline = DateTime.UtcNow.AddSeconds(300);
        while (expired is null && DateTime.UtcNow < deadline)
        {
            await Task.Delay(TimeSpan.FromSeconds(2), cancellationToken);
            expired = (await Messages.PeekAsync(queue, SubQueueKind.DeadLetter, null, 25, cancellationToken))
                .FirstOrDefault(item => item.MessageId == message.MessageId);
        }

        expired.ShouldNotBeNull("the expired message did not reach the dead-letter queue within 300 s");
        MessageDetail? detail = await Messages.GetDetailAsync(queue, SubQueueKind.DeadLetter, expired.SequenceNumber,
            cancellationToken);
        detail.ShouldNotBeNull();
        detail.DeadLetterReason.ShouldBe("TTLExpiredException");
    }
}
