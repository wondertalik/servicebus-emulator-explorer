using System.Text.RegularExpressions;
using Azure.Messaging.ServiceBus;
using Microsoft.AspNetCore.Mvc.Testing;
using ModelContextProtocol.Protocol;
using ServiceBusEmulatorExplorer.IntegrationTests.Fixtures;
using ServiceBusEmulatorExplorer.Mcp.Models;

namespace ServiceBusEmulatorExplorer.IntegrationTests.Mcp;

[Collection(EmulatorCollection.Name)]
public sealed class McpPurgeTests(EmulatorFixture fixture, ITestContextAccessor testContextAccessor)
{
    private CancellationToken CancellationToken => testContextAccessor.Current.CancellationToken;

    [Fact]
    public async Task McpPurge_empties_one_sub_queue_and_leaves_the_other_in_both_directions_without_logging_bodies()
    {
        const string bodyMarker = "purge-body-marker-61aa";
        await using (ServiceBusSender sender = fixture.Client.CreateSender("mcp-purge"))
        {
            await sender.SendMessagesAsync(Enumerable.Range(1, 8).Select(i =>
                    new ServiceBusMessage($$"""{"secret":"{{bodyMarker}}"}""") { MessageId = $"mcp-purge-{i}" }),
                CancellationToken);
        }

        await using (ServiceBusReceiver receiver = fixture.Client.CreateReceiver("mcp-purge"))
        {
            for (int i = 0; i < 3; i++)
            {
                ServiceBusReceivedMessage received =
                    await receiver.ReceiveMessageAsync(EmulatorFixture.ReceiveWait, CancellationToken);
                await receiver.DeadLetterMessageAsync(received, "test-reason", cancellationToken: CancellationToken);
            }
        }

        CapturingLoggerProvider capture = new();
        await using WebApplicationFactory<Program> factory = SendMessageTests.TraceFactory(fixture, capture);
        await using McpTestClient mcp = await McpTestClient.ConnectAsync(factory, CancellationToken);

        PurgeToolResult active = await PurgeAsync(mcp, "active");
        int deadLettersLeft = (await PeekAsync(mcp, "dead-letter")).Count;
        PurgeToolResult dead = await PurgeAsync(mcp, "dead-letter");

        active.ShouldBe(new PurgeToolResult("queue mcp-purge", "active", 5, true, null));
        deadLettersLeft.ShouldBe(3);
        dead.ShouldBe(new PurgeToolResult("queue mcp-purge", "dead-letter", 3, true, null));
        (await PeekAsync(mcp, "active")).ShouldBeEmpty();
        (await PeekAsync(mcp, "dead-letter")).ShouldBeEmpty();
        capture.Entries.ShouldContain(entry => entry.Message.Contains("Tool purge: removed 5"));
        capture.Entries.ShouldNotContain(entry => entry.Text.Contains(bodyMarker));
    }

    [Fact]
    public async Task McpPurge_without_subQueue_is_an_argument_error_naming_it()
    {
        await using McpTestClient mcp = await McpTestClient.ConnectAsync(fixture.McpFactory, CancellationToken);

        CallToolResult result = await mcp.CallAsync("purge",
            new Dictionary<string, object?> { ["queue"] = "mcp-purge" }, CancellationToken);

        McpTestClient.ErrorText(result)
            .ShouldBe("subQueue is required: active or dead-letter; purge never picks one for you.");
    }

    [Fact]
    public async Task McpPurge_is_refused_on_a_session_queue_with_the_ui_message()
    {
        await using McpTestClient mcp = await McpTestClient.ConnectAsync(fixture.McpFactory, CancellationToken);

        CallToolResult result = await mcp.CallAsync("purge",
            new Dictionary<string, object?> { ["queue"] = "mcp-peek-sessions", ["subQueue"] = "active" },
            CancellationToken);

        McpTestClient.ErrorText(result).ShouldBe(
            "mcp-peek-sessions requires sessions; purge, re-send, dead-letter and receive need a session-aware receive, which the explorer does not do.");
    }

    [Fact]
    public async Task McpPurge_cancelled_by_the_client_reports_nothing_false()
    {
        await using (ServiceBusSender sender = fixture.Client.CreateSender("mcp-purge-cancel"))
        {
            for (int batch = 0; batch < 3; batch++)
            {
                string prefix = $"mcp-purge-cancel-{batch}";
                await sender.SendMessagesAsync(Enumerable.Range(1, 100).Select(i =>
                    new ServiceBusMessage("{}") { MessageId = $"{prefix}-{i}" }), CancellationToken);
            }
        }

        CapturingLoggerProvider capture = new();
        ClientGivesUp givesUp = new();
        await using WebApplicationFactory<Program> factory =
            SendMessageTests.TraceFactory(fixture, capture, configure: givesUp.AddTo);
        await using McpTestClient mcp = await McpTestClient.ConnectAsync(factory, CancellationToken);
        using CancellationTokenSource leave = CancellationTokenSource.CreateLinkedTokenSource(CancellationToken);
        // The client gives up exactly when the first batch of 100 is removed and 200 messages are left.
        // ReSharper disable once AccessToDisposedClosure
        givesUp.At(capture,
            entry => entry.Message.StartsWith("Purge of ") && entry.Message.Contains("mcp-purge-cancel"),
            leave);

        // The client gives up; over the in-process test server the abort can surface as an HTTP error instead.
        Exception gaveUp = await Should.ThrowAsync<Exception>(() => mcp.CallAsync("purge",
            new Dictionary<string, object?> { ["queue"] = "mcp-purge-cancel", ["subQueue"] = "active" }, leave.Token));
        (gaveUp is OperationCanceledException or HttpRequestException).ShouldBeTrue(gaveUp.ToString());

        // The server finishes on its own: the service logs what it removed before it saw the cancellation.
        int removed = await RemovedAsync(capture);
        givesUp.ServerSawTheAbort.ShouldBeTrue();
        removed.ShouldBeInRange(100, 299);
        // Peek also shows messages that are locked, so this is everything the purge did not remove.
        (await PeekAllAsync(mcp, "mcp-purge-cancel")).ShouldBe(300 - removed);
    }

    private async Task<int> RemovedAsync(CapturingLoggerProvider capture)
    {
        DateTimeOffset until = DateTimeOffset.UtcNow.AddSeconds(30);
        while (true)
        {
            CapturedLog? line = capture.Entries.FirstOrDefault(entry =>
                entry.Message.StartsWith("Purged ") && entry.Message.Contains("mcp-purge-cancel"));
            if (line is not null)
            {
                line.Message.ShouldContain("before it was cancelled");
                return int.Parse(Regex.Match(line.Message, @"^Purged (\d+) ").Groups[1].Value);
            }

            DateTimeOffset.UtcNow.ShouldBeLessThan(until, "the purge never logged its outcome");
            await Task.Delay(TimeSpan.FromMilliseconds(200), CancellationToken);
        }
    }

    private async Task<PurgeToolResult> PurgeAsync(McpTestClient mcp, string subQueue)
    {
        return McpTestClient.Read<PurgeToolResult>(await mcp.CallAsync("purge",
            new Dictionary<string, object?> { ["queue"] = "mcp-purge", ["subQueue"] = subQueue }, CancellationToken));
    }

    private async Task<IReadOnlyList<PeekedMessage>> PeekAsync(McpTestClient mcp, string subQueue)
    {
        return McpTestClient.Read<PeekResult>(await mcp.CallAsync("peek_messages",
                new Dictionary<string, object?>
                    { ["queue"] = "mcp-purge", ["subQueue"] = subQueue, ["maxCount"] = 100 },
                CancellationToken))
            .Messages;
    }

    private async Task<int> PeekAllAsync(McpTestClient mcp, string queue)
    {
        int count = 0;
        long? from = null;
        do
        {
            PeekResult page = McpTestClient.Read<PeekResult>(await mcp.CallAsync("peek_messages",
                new Dictionary<string, object?>
                    { ["queue"] = queue, ["maxCount"] = 100, ["fromSequenceNumber"] = from },
                CancellationToken));
            count += page.Messages.Count;
            from = page.NextSequenceNumber;
        } while (from is not null);

        return count;
    }
}
