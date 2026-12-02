using Azure.Messaging.ServiceBus;
using Microsoft.Extensions.DependencyInjection;
using ServiceBusEmulatorExplorer.Models;
using ServiceBusEmulatorExplorer.Services;

namespace ServiceBusEmulatorExplorer.IntegrationTests.Fixtures;

/// <summary>
/// Puts known dead letters on a queue that several sequential tests share.
/// </summary>
public static class DeadLetterSeeder
{
    /// <summary>
    /// Empties the active sub-queue, sends the messages, dead-letters them and waits until a peek sees them in the
    /// dead-letter queue. Returns their sequence numbers by message ID.
    /// </summary>
    public static async Task<Dictionary<string, long>> SeedAsync(EmulatorFixture fixture, EntityAddress queue,
        IReadOnlyList<(string Id, string Body)> messages, CancellationToken cancellationToken)
    {
        IMessageService service = fixture.Factory.Services.GetRequiredService<IMessageService>();
        await service.PurgeAsync(queue, SubQueueKind.Main, cancellationToken);
        await using (ServiceBusSender sender = fixture.Client.CreateSender(queue.QueueOrTopic))
        {
            foreach (IEnumerable<(string Id, string Body)> chunk in messages.Chunk(100))
            {
                await sender.SendMessagesAsync(chunk.Select(message =>
                        new ServiceBusMessage(message.Body)
                            { MessageId = message.Id, ContentType = "application/json" }),
                    cancellationToken);
            }
        }

        await using (ServiceBusReceiver receiver = fixture.Client.CreateReceiver(queue.QueueOrTopic))
        {
            int deadLettered = 0;
            while (deadLettered < messages.Count)
            {
                IReadOnlyList<ServiceBusReceivedMessage> batch = await receiver.ReceiveMessagesAsync(
                    messages.Count - deadLettered, EmulatorFixture.ReceiveWait, cancellationToken);
                foreach (ServiceBusReceivedMessage received in batch)
                {
                    await receiver.DeadLetterMessageAsync(received, "validation-failed", "test dead-letter",
                        cancellationToken);
                    deadLettered++;
                }
            }
        }

        DateTimeOffset until = DateTimeOffset.UtcNow.AddSeconds(10);
        HashSet<string> ids = [.. messages.Select(message => message.Id)];
        while (true)
        {
            IReadOnlyList<MessageSummary> dead =
                await service.PeekAsync(queue, SubQueueKind.DeadLetter, null, 5000, cancellationToken);
            Dictionary<string, long> found = dead.Where(message => ids.Contains(message.MessageId))
                .ToDictionary(message => message.MessageId, message => message.SequenceNumber);
            if (found.Count == messages.Count)
            {
                return found;
            }

            DateTimeOffset.UtcNow.ShouldBeLessThan(until, "the dead letters did not show up");
            await Task.Delay(TimeSpan.FromMilliseconds(300), cancellationToken);
        }
    }
}
