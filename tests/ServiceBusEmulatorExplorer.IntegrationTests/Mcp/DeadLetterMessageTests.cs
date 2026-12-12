using System.Text.Json;
using Azure.Messaging.ServiceBus;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using ServiceBusEmulatorExplorer.IntegrationTests.Fixtures;
using ServiceBusEmulatorExplorer.Mcp.Models;
using ServiceBusEmulatorExplorer.Models;
using ServiceBusEmulatorExplorer.Services;

namespace ServiceBusEmulatorExplorer.IntegrationTests.Mcp;

/// <summary>
/// <c>dead_letter_message</c> on <c>dead-letter-action</c> and <c>mcp-write-topic</c>. The emulator allows 50
/// queues and topics, so the queue is shared with the service's own tests: every test empties it first, and the
/// tests of the collection run one after another. Every result is checked against the tool's output schema.
/// </summary>
[Collection(EmulatorCollection.Name)]
public sealed class DeadLetterMessageTests(EmulatorFixture fixture, ITestContextAccessor testContextAccessor)
{
    private const string QueueName = "dead-letter-action";

    private static readonly EntityAddress Queue = EntityAddress.ForQueue(QueueName);

    private CancellationToken CancellationToken => testContextAccessor.Current.CancellationToken;

    private IMessageService Messages => fixture.Factory.Services.GetRequiredService<IMessageService>();

    [Fact]
    public async Task DeadLetterMessage_by_message_id_moves_it_with_the_reason_and_description()
    {
        await SeedAsync(("dlm-id-1", "{}"), ("dlm-id-2", "{}"));
        await using McpTestClient mcp = await McpTestClient.ConnectAsync(fixture.McpFactory, CancellationToken);

        DeadLetterToolResult result = await DeadLetterAsync(mcp, new()
        {
            ["queue"] = QueueName, ["messageId"] = "dlm-id-1", ["reason"] = "ValidationFailed",
            ["description"] = "price is missing"
        });

        result.Entity.ShouldBe("queue dead-letter-action");
        (result.DeadLettered, result.NotFound, result.Scanned, result.ForwardedTo, result.Note)
            .ShouldBe((1, false, 2, null, null));
        result.Released.ShouldBeEmpty();
        DeadLetterToolOutcome outcome = result.Outcomes.ShouldHaveSingleItem();
        outcome.ShouldBe(new DeadLetterToolOutcome(result.Matches.ShouldHaveSingleItem(), "deadLettered",
            "dlm-id-1", null));
        PeekedMessage dead = (await DeadLettersAsync(mcp, 1)).ShouldHaveSingleItem();
        (dead.MessageId, dead.DeadLetterReason, dead.DeadLetterErrorDescription)
            .ShouldBe(("dlm-id-1", "ValidationFailed", "price is missing"));
        (await ActiveIdsAsync()).ShouldBe(["dlm-id-2"]);
    }

    [Fact]
    public async Task DeadLetterMessage_by_sequence_number_uses_the_default_reason()
    {
        long sequence = (await SeedAsync(("dlm-seq-1", "{}"))).ShouldHaveSingleItem();
        await using McpTestClient mcp = await McpTestClient.ConnectAsync(fixture.McpFactory, CancellationToken);

        DeadLetterToolResult result =
            await DeadLetterAsync(mcp, new() { ["queue"] = QueueName, ["sequenceNumber"] = sequence });

        result.DeadLettered.ShouldBe(1);
        PeekedMessage dead = (await DeadLettersAsync(mcp, 1)).ShouldHaveSingleItem();
        (dead.DeadLetterReason, dead.DeadLetterErrorDescription).ShouldBe(("DeadLetteredByExplorer", null));
    }

    [Fact]
    public async Task DeadLetterMessage_by_body_field_moves_the_match()
    {
        await SeedAsync(("dlm-body-1", """{"order":{"id":"ORD-1"}}"""), ("dlm-body-2", """{"order":{"id":"ORD-2"}}"""));
        await using McpTestClient mcp = await McpTestClient.ConnectAsync(fixture.McpFactory, CancellationToken);

        DeadLetterToolResult result = await DeadLetterAsync(mcp,
            new() { ["queue"] = QueueName, ["bodyField"] = "order.id", ["bodyValue"] = "ORD-1" });

        result.Outcomes.ShouldHaveSingleItem().MessageId.ShouldBe("dlm-body-1");
        (await ActiveIdsAsync()).ShouldBe(["dlm-body-2"]);
    }

    [Fact]
    public async Task DeadLetterMessage_with_no_match_returns_notFound_and_the_scanned_count()
    {
        await SeedAsync(("dlm-none-1", "{}"), ("dlm-none-2", "{}"));
        await using McpTestClient mcp = await McpTestClient.ConnectAsync(fixture.McpFactory, CancellationToken);

        DeadLetterToolResult result =
            await DeadLetterAsync(mcp, new() { ["queue"] = QueueName, ["messageId"] = "dlm-no-such-id" });

        (result.DeadLettered, result.NotFound, result.Scanned).ShouldBe((0, true, 2));
        result.Note.ShouldBe("No message matches; 2 were examined. Nothing was changed.");
        result.Matches.ShouldBeEmpty();
        result.Outcomes.ShouldBeEmpty();
        (await ActiveIdsAsync()).ShouldBe(["dlm-none-1", "dlm-none-2"]);
    }

    [Fact]
    public async Task DeadLetterMessage_with_several_matches_changes_nothing_unless_allMatches()
    {
        long[] sequences = await SeedAsync(("dlm-many-1", """{"kind":"a"}"""), ("dlm-many-2", """{"kind":"a"}"""),
            ("dlm-many-3", """{"kind":"b"}"""));
        await using McpTestClient mcp = await McpTestClient.ConnectAsync(fixture.McpFactory, CancellationToken);
        Dictionary<string, object?> arguments =
            new() { ["queue"] = QueueName, ["bodyField"] = "kind", ["bodyValue"] = "a" };

        DeadLetterToolResult first = await DeadLetterAsync(mcp, arguments);
        string[] afterFirst = await ActiveIdsAsync();
        arguments["allMatches"] = true;
        DeadLetterToolResult second = await DeadLetterAsync(mcp, arguments);

        first.DeadLettered.ShouldBe(0);
        first.Matches.ShouldBe(sequences[..2]);
        first.Note.ShouldNotBeNull().ShouldStartWith("2 messages match; nothing was changed.");
        afterFirst.ShouldBe(["dlm-many-1", "dlm-many-2", "dlm-many-3"]);
        second.DeadLettered.ShouldBe(2);
        second.Outcomes.Select(outcome => outcome.Status).ShouldBe(["deadLettered", "deadLettered"]);
        (await ActiveIdsAsync()).ShouldBe(["dlm-many-3"]);
    }

    [Fact]
    public async Task DeadLetterMessage_refuses_a_match_that_is_not_at_the_front_and_changes_nothing()
    {
        await SeedAsync(("dlm-front-1", "{}"), ("dlm-front-2", "{}"));
        await using McpTestClient mcp = await McpTestClient.ConnectAsync(fixture.McpFactory, CancellationToken);

        CallToolResult result = await mcp.CallAsync("dead_letter_message",
            new Dictionary<string, object?> { ["queue"] = QueueName, ["messageId"] = "dlm-front-2" },
            CancellationToken);

        McpTestClient.ErrorText(result).ShouldBe(
            "Only the messages at the front of dead-letter-action can be dead-lettered. 1 message is in front of " +
            "the selected ones and not selected: select them too, or receive or purge them first.");
        (await ActiveIdsAsync()).ShouldBe(["dlm-front-1", "dlm-front-2"]);
        (await Messages.PeekAsync(Queue, SubQueueKind.DeadLetter, null, 25, CancellationToken)).ShouldBeEmpty();
    }

    [Fact]
    public async Task DeadLetterMessage_from_a_subscription_moves_only_that_subscriptions_copy()
    {
        EntityAddress a = EntityAddress.ForSubscription("mcp-write-topic", "mcp-write-a");
        EntityAddress b = EntityAddress.ForSubscription("mcp-write-topic", "mcp-write-b");
        await PurgeSubscriptionsAsync(a, b);
        try
        {
            await using (ServiceBusSender sender = fixture.Client.CreateSender("mcp-write-topic"))
            {
                await sender.SendMessageAsync(new ServiceBusMessage("{}") { MessageId = "dlm-sub-1" },
                    CancellationToken);
            }

            await WaitForAsync(async () =>
                (await Messages.PeekAsync(a, SubQueueKind.Main, null, 25, CancellationToken)).Count == 1 &&
                (await Messages.PeekAsync(b, SubQueueKind.Main, null, 25, CancellationToken)).Count == 1);
            await using McpTestClient mcp = await McpTestClient.ConnectAsync(fixture.McpFactory, CancellationToken);

            DeadLetterToolResult result = await DeadLetterAsync(mcp, new()
            {
                ["topic"] = "mcp-write-topic", ["subscription"] = "mcp-write-a", ["messageId"] = "dlm-sub-1"
            });

            result.Entity.ShouldBe("topic mcp-write-topic subscription mcp-write-a");
            result.DeadLettered.ShouldBe(1);
            await WaitForAsync(async () =>
                (await Messages.PeekAsync(a, SubQueueKind.DeadLetter, null, 25, CancellationToken)).Count == 1);
            (await Messages.PeekAsync(a, SubQueueKind.Main, null, 25, CancellationToken)).ShouldBeEmpty();
            (await Messages.PeekAsync(b, SubQueueKind.Main, null, 25, CancellationToken))
                .ShouldHaveSingleItem().MessageId.ShouldBe("dlm-sub-1");
            (await Messages.PeekAsync(b, SubQueueKind.DeadLetter, null, 25, CancellationToken)).ShouldBeEmpty();
        }
        finally
        {
            // The topic belongs to the re-send tests too: leave nothing behind.
            await PurgeSubscriptionsAsync(a, b);
        }
    }

    [Fact]
    public async Task DeadLetterMessage_is_refused_on_a_session_queue()
    {
        await using McpTestClient mcp = await McpTestClient.ConnectAsync(fixture.McpFactory, CancellationToken);

        CallToolResult result = await mcp.CallAsync("dead_letter_message",
            new Dictionary<string, object?> { ["queue"] = "mcp-peek-sessions", ["sequenceNumber"] = 1L },
            CancellationToken);

        McpTestClient.ErrorText(result).ShouldBe(
            "mcp-peek-sessions requires sessions; purge, re-send, dead-letter and receive need a session-aware receive, which the explorer does not do.");
    }

    [Theory]
    [InlineData("none",
        "Give one selector: messageId, sequenceNumber, or bodyField with bodyValue. peek_messages shows them.")]
    [InlineData("reason", "reason must not be empty; leave it out for the default DeadLetteredByExplorer.")]
    [InlineData("long-reason", "reason is 4097 characters; at most 4096 are allowed.")]
    [InlineData("long-description", "description is 4097 characters; at most 4096 are allowed.")]
    public async Task DeadLetterMessage_names_the_argument_that_is_wrong(string error, string message)
    {
        await using McpTestClient mcp = await McpTestClient.ConnectAsync(fixture.McpFactory, CancellationToken);
        Dictionary<string, object?> arguments = error switch
        {
            "none" => new() { ["queue"] = QueueName },
            "reason" => new() { ["queue"] = QueueName, ["messageId"] = "a", ["reason"] = " " },
            "long-reason" => new() { ["queue"] = QueueName, ["messageId"] = "a", ["reason"] = new string('r', 4097) },
            _ => new() { ["queue"] = QueueName, ["messageId"] = "a", ["description"] = new string('d', 4097) }
        };

        CallToolResult result = await mcp.CallAsync("dead_letter_message", arguments, CancellationToken);

        McpTestClient.ErrorText(result).ShouldBe(message);
    }

    [Fact]
    public async Task DeadLetterMessage_logs_no_selector_value_reason_description_or_body_with_the_level_at_trace()
    {
        const string bodyMarker = "dlm-body-marker-4a1e";
        const string idMarker = "dlm-id-marker-8c02";
        const string reasonMarker = "dlm-reason-marker-d7f3";
        const string descriptionMarker = "dlm-description-marker-19b6";
        await SeedAsync((idMarker, $$"""{"secret":"{{bodyMarker}}"}"""));
        CapturingLoggerProvider capture = new();
        await using WebApplicationFactory<Program> factory = SendMessageTests.TraceFactory(fixture, capture);
        await using McpTestClient mcp = await McpTestClient.ConnectAsync(factory, CancellationToken);

        DeadLetterToolResult result = await DeadLetterAsync(mcp, new()
        {
            ["queue"] = QueueName, ["bodyField"] = "secret", ["bodyValue"] = bodyMarker, ["reason"] = reasonMarker,
            ["description"] = descriptionMarker
        });
        CallToolResult refused = await mcp.CallAsync("dead_letter_message", new Dictionary<string, object?>
        {
            ["queue"] = QueueName, ["messageId"] = idMarker, ["reason"] = new string('x', 4097) + reasonMarker
        }, CancellationToken);

        result.DeadLettered.ShouldBe(1);
        refused.IsError.ShouldBe(true);
        capture.Entries.ShouldContain(entry => entry.Message.Contains("Tool dead_letter_message"));
        capture.ShouldHaveCapturedAtTrace();
        foreach (string marker in new[] { bodyMarker, idMarker, reasonMarker, descriptionMarker })
        {
            capture.Entries.ShouldNotContain(entry => entry.Text.Contains(marker));
        }
    }

    /// <summary>
    /// Calls the tool and checks its structured content against the output schema tools/list gives for it.
    /// </summary>
    private async Task<DeadLetterToolResult> DeadLetterAsync(McpTestClient mcp, Dictionary<string, object?> arguments)
    {
        IList<McpClientTool> tools = await mcp.Client.ListToolsAsync(cancellationToken: CancellationToken);
        JsonElement schema = tools.Single(item => item.Name == "dead_letter_message").ProtocolTool.OutputSchema
            .ShouldNotBeNull();

        CallToolResult result = await mcp.CallAsync("dead_letter_message", arguments, CancellationToken);

        JsonElement structured = McpTestClient.Structured(result);
        OutputSchema.Violations(schema, structured).ShouldBeEmpty(structured.GetRawText());
        return McpTestClient.Read<DeadLetterToolResult>(result);
    }

    /// <summary>
    /// Empties the queue, sends the messages and returns their sequence numbers in that order.
    /// </summary>
    private async Task<long[]> SeedAsync(params (string Id, string Body)[] messages)
    {
        await Messages.PurgeAsync(Queue, SubQueueKind.Main, CancellationToken);
        await Messages.PurgeAsync(Queue, SubQueueKind.DeadLetter, CancellationToken);
        await using ServiceBusSender sender = fixture.Client.CreateSender(QueueName);
        foreach ((string id, string body) in messages)
        {
            await sender.SendMessageAsync(
                new ServiceBusMessage(body) { MessageId = id, ContentType = "application/json" }, CancellationToken);
        }

        IReadOnlyList<MessageSummary> active =
            await Messages.PeekAsync(Queue, SubQueueKind.Main, null, 100, CancellationToken);
        active.Select(message => message.MessageId).ShouldBe(messages.Select(message => message.Id));
        return [.. active.Select(message => message.SequenceNumber)];
    }

    private async Task<string[]> ActiveIdsAsync()
    {
        return
        [
            .. (await Messages.PeekAsync(Queue, SubQueueKind.Main, null, 100, CancellationToken))
            .Select(message => message.MessageId)
        ];
    }

    private async Task<IReadOnlyList<PeekedMessage>> DeadLettersAsync(McpTestClient mcp, int expected)
    {
        IReadOnlyList<PeekedMessage> dead = [];
        await WaitForAsync(async () =>
        {
            CallToolResult result = await mcp.CallAsync("peek_messages",
                new Dictionary<string, object?> { ["queue"] = QueueName, ["subQueue"] = "dead-letter" },
                CancellationToken);
            dead = McpTestClient.Read<PeekResult>(result).Messages;
            return dead.Count >= expected;
        });
        return dead;
    }

    private async Task PurgeSubscriptionsAsync(params EntityAddress[] subscriptions)
    {
        foreach (EntityAddress subscription in subscriptions)
        {
            await Messages.PurgeAsync(subscription, SubQueueKind.Main, CancellationToken);
            await Messages.PurgeAsync(subscription, SubQueueKind.DeadLetter, CancellationToken);
        }
    }

    /// <summary>
    /// Waits up to 10 seconds: the emulator shows dead letters and topic deliveries a moment late.
    /// </summary>
    private async Task WaitForAsync(Func<Task<bool>> condition)
    {
        DateTimeOffset until = DateTimeOffset.UtcNow.AddSeconds(10);
        while (!await condition())
        {
            DateTimeOffset.UtcNow.ShouldBeLessThan(until, "the emulator did not show the expected messages");
            await Task.Delay(TimeSpan.FromMilliseconds(300), CancellationToken);
        }
    }
}
