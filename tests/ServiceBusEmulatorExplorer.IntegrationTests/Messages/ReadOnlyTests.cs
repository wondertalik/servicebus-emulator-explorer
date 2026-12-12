using Azure.Messaging.ServiceBus;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using ServiceBusEmulatorExplorer.IntegrationTests.Fixtures;
using ServiceBusEmulatorExplorer.Models;
using ServiceBusEmulatorExplorer.Services;

namespace ServiceBusEmulatorExplorer.IntegrationTests.Messages;

[Collection(EmulatorCollection.Name)]
public sealed class ReadOnlyTests(EmulatorFixture fixture, ITestContextAccessor testContextAccessor)
{
    [Fact]
    public async Task ReadOnly_mode_refuses_send_purge_resend_and_dead_letter_and_changes_nothing()
    {
        CancellationToken cancellationToken = testContextAccessor.Current.CancellationToken;
        await using (ServiceBusSender sender = fixture.Client.CreateSender("readonly-target"))
        {
            await sender.SendMessageAsync(new ServiceBusMessage("keep me") { MessageId = "readonly-target-1" },
                cancellationToken);
        }

        await using WebApplicationFactory<Program> readOnly =
            fixture.CreateFactory(new Dictionary<string, string?> { ["Explorer:ReadOnly"] = "true" });
        IMessageService messages = readOnly.Services.GetRequiredService<IMessageService>();
        EntityAddress queue = EntityAddress.ForQueue("readonly-target");

        WriteRefusedException send = await Should.ThrowAsync<WriteRefusedException>(() =>
            messages.SendAsync(SendTarget.Queue("readonly-target"), new OutgoingMessage { Body = "{}" },
                cancellationToken));
        WriteRefusedException purge = await Should.ThrowAsync<WriteRefusedException>(() =>
            messages.PurgeAsync(queue, SubQueueKind.Main, cancellationToken));
        WriteRefusedException resend = await Should.ThrowAsync<WriteRefusedException>(() =>
            messages.ResendDeadLettersAsync(queue, [1], cancellationToken));

        WriteRefusedException deadLetter = await Should.ThrowAsync<WriteRefusedException>(() =>
            messages.DeadLetterAsync(queue, [1], "TestReason", null, cancellationToken));

        new[] { send.Reason, purge.Reason, resend.Reason, deadLetter.Reason }
            .ShouldAllBe(reason => reason == WriteRefusal.ReadOnly);
        (await messages.PeekAsync(queue, SubQueueKind.Main, null, 10, cancellationToken))
            .Select(message => message.MessageId).ShouldBe(["readonly-target-1"]);
    }
}
