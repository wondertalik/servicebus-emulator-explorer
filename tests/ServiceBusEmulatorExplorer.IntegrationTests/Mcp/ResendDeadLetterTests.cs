using Azure.Messaging.ServiceBus;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Protocol;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using ServiceBusEmulatorExplorer.IntegrationTests.Fixtures;
using ServiceBusEmulatorExplorer.Mcp.Models;
using ServiceBusEmulatorExplorer.Models;
using ServiceBusEmulatorExplorer.Services;

namespace ServiceBusEmulatorExplorer.IntegrationTests.Mcp;

/// <summary>
/// <c>resend_dead_letter</c> on <c>mcp-resend</c> and <c>mcp-write-topic</c>. The tests share these entities, so each
/// one first empties the active sub-queue, dead-letters only its own messages and asserts only on its own IDs.
/// </summary>
[Collection(EmulatorCollection.Name)]
public sealed class ResendDeadLetterTests(EmulatorFixture fixture, ITestContextAccessor testContextAccessor)
{
    private static readonly EntityAddress Queue = EntityAddress.ForQueue("mcp-resend");

    private CancellationToken CancellationToken => testContextAccessor.Current.CancellationToken;

    [Fact]
    public async Task
        ResendDeadLetter_by_message_id_re_sends_that_one_and_a_second_call_right_after_finds_nothing_locked()
    {
        Dictionary<string, long> dead = await DeadLetterAsync(Queue, "rdl-id-1", "rdl-id-2");
        await using McpTestClient mcp = await ConnectAsync();

        ResendToolResult first = await ResendAsync(mcp, new() { ["queue"] = "mcp-resend", ["messageId"] = "rdl-id-1" });
        ResendToolResult second =
            await ResendAsync(mcp, new() { ["queue"] = "mcp-resend", ["messageId"] = "rdl-id-2" });

        first.ShouldSatisfyAllConditions(
            () => first.Resent.ShouldBe(1),
            () => first.NotFound.ShouldBeFalse(),
            () => first.Matches.ShouldBe([dead["rdl-id-1"]]),
            () => first.Outcomes.ShouldBe([new ResendToolOutcome(dead["rdl-id-1"], "resent", "rdl-id-1", null, null)]),
            () => first.Entity.ShouldBe("queue mcp-resend"),
            () => first.Target.ShouldBe("queue mcp-resend"));
        second.Outcomes.ShouldBe([new ResendToolOutcome(dead["rdl-id-2"], "resent", "rdl-id-2", null, null)]);
        (await IdsAsync(mcp, "active")).ShouldContain("rdl-id-1");
        (await IdsAsync(mcp, "active")).ShouldContain("rdl-id-2");
        (await IdsAsync(mcp, "dead-letter")).ShouldNotContain(id => id.StartsWith("rdl-id-"));
    }

    [Fact]
    public async Task ResendDeadLetter_by_sequence_number_re_sends_that_one_only()
    {
        Dictionary<string, long> dead = await DeadLetterAsync(Queue, "rdl-seq-1", "rdl-seq-2");
        await using McpTestClient mcp = await ConnectAsync();

        ResendToolResult result = await ResendAsync(mcp,
            new() { ["queue"] = "mcp-resend", ["sequenceNumber"] = dead["rdl-seq-2"] });

        result.Outcomes.ShouldBe([new ResendToolOutcome(dead["rdl-seq-2"], "resent", "rdl-seq-2", null, null)]);
        (await IdsAsync(mcp, "dead-letter")).ShouldContain("rdl-seq-1");
        (await IdsAsync(mcp, "dead-letter")).ShouldNotContain("rdl-seq-2");
    }

    [Theory]
    [InlineData("order.id", "rdl-body-nested")]
    [InlineData("order.lines.1.qty", "3")]
    [InlineData("order.paid", "true")]
    public async Task ResendDeadLetter_by_body_field_matches_a_nested_field_compared_as_text(string field, string value)
    {
        string id = $"rdl-body-{field.Replace('.', '-')}";
        string body =
            $$$"""{"order":{"id":"rdl-body-nested-{{{field}}}","lines":[{"qty":1},{"qty":3}],"paid":true,"tag":"{{{id}}}"}}""";
        Dictionary<string, long> dead = await DeadLetterAsync(Queue, [(id, body)]);
        // Make the value unique to this test where the field is the order ID.
        string match = field == "order.id" ? $"rdl-body-nested-{field}" : value;
        await using McpTestClient mcp = await ConnectAsync();

        ResendToolResult result = await ResendAsync(mcp, new()
        {
            ["queue"] = "mcp-resend", ["bodyField"] = field, ["bodyValue"] = match, ["allMatches"] = field != "order.id"
        });

        result.Outcomes.ShouldContain(new ResendToolOutcome(dead[id], "resent", id, null, null));
    }

    [Fact]
    public async Task ResendDeadLetter_with_no_match_returns_notFound_and_the_scanned_count()
    {
        await DeadLetterAsync(Queue, "rdl-none-1");
        await using McpTestClient mcp = await ConnectAsync();

        ResendToolResult result = await ResendAsync(mcp,
            new() { ["queue"] = "mcp-resend", ["bodyField"] = "order.id", ["bodyValue"] = "no-such-order" });

        result.Resent.ShouldBe(0);
        result.NotFound.ShouldBeTrue();
        result.Scanned.ShouldBeGreaterThanOrEqualTo(1);
        result.Note.ShouldBe($"No dead letter matches; {result.Scanned} were examined. Nothing was re-sent.");
        (await IdsAsync(mcp, "dead-letter")).ShouldContain("rdl-none-1");
    }

    [Fact]
    public async Task ResendDeadLetter_with_several_matches_re_sends_nothing_unless_allMatches()
    {
        const string body = """{"batch":"rdl-many"}""";
        Dictionary<string, long> dead = await DeadLetterAsync(Queue, [("rdl-many-1", body), ("rdl-many-2", body)]);
        await using McpTestClient mcp = await ConnectAsync();
        Dictionary<string, object?> select = new()
            { ["queue"] = "mcp-resend", ["bodyField"] = "batch", ["bodyValue"] = "rdl-many" };

        ResendToolResult refused = await ResendAsync(mcp, select);
        ResendToolResult all = await ResendAsync(mcp, new(select) { ["allMatches"] = true });

        refused.Resent.ShouldBe(0);
        refused.NotFound.ShouldBeFalse();
        refused.Matches.ShouldBe([dead["rdl-many-1"], dead["rdl-many-2"]], ignoreOrder: true);
        refused.Outcomes.ShouldBeEmpty();
        refused.Note.ShouldBe("2 dead letters match; nothing was re-sent. Call again with allMatches true to " +
                              "re-send all of them, or select one by sequenceNumber.");
        all.Resent.ShouldBe(2);
        all.Outcomes.Select(outcome => outcome.OriginalMessageId)
            .ShouldBe(["rdl-many-1", "rdl-many-2"], ignoreOrder: true);
        (await IdsAsync(mcp, "dead-letter")).ShouldNotContain(id => id.StartsWith("rdl-many-"));
    }

    [Fact]
    public async Task ResendDeadLetter_from_a_subscription_sends_the_copy_to_the_topic_so_every_subscription_gets_it()
    {
        EntityAddress subscriptionA = EntityAddress.ForSubscription("mcp-write-topic", "mcp-write-a");
        await fixture.Factory.Services.GetRequiredService<IMessageService>()
            .PurgeAsync(subscriptionA, SubQueueKind.Main, CancellationToken);
        await using (ServiceBusSender sender = fixture.Client.CreateSender("mcp-write-topic"))
        {
            await sender.SendMessageAsync(new ServiceBusMessage("{}") { MessageId = "rdl-sub-1" }, CancellationToken);
        }

        await using (ServiceBusReceiver receiver = fixture.Client.CreateReceiver("mcp-write-topic", "mcp-write-a"))
        {
            ServiceBusReceivedMessage received =
                await receiver.ReceiveMessageAsync(EmulatorFixture.ReceiveWait, CancellationToken);
            received.MessageId.ShouldBe("rdl-sub-1");
            await receiver.DeadLetterMessageAsync(received, "test-reason", cancellationToken: CancellationToken);
        }

        await using McpTestClient mcp = await ConnectAsync();
        ResendToolResult result = await ResendAsync(mcp, new()
        {
            ["topic"] = "mcp-write-topic", ["subscription"] = "mcp-write-a", ["messageId"] = "rdl-sub-1"
        });

        result.Target.ShouldBe("topic mcp-write-topic");
        result.Resent.ShouldBe(1);
        (await WaitForIdsAsync(mcp, "mcp-write-a", "rdl-sub-1", 1)).ShouldBe(1);
        // mcp-write-b still has the original and now also the copy.
        (await WaitForIdsAsync(mcp, "mcp-write-b", "rdl-sub-1", 2)).ShouldBe(2);
    }

    [Fact]
    public async Task ResendDeadLetter_keeps_the_dead_letter_when_the_send_fails()
    {
        Dictionary<string, long> dead = await DeadLetterAsync(Queue, "rdl-fail-1");
        ServiceBusClient real = fixture.Client;
        ServiceBusClient failing = Substitute.For<ServiceBusClient>();
        failing.CreateReceiver(Arg.Any<string>(), Arg.Any<ServiceBusReceiverOptions>())
            .Returns(call => real.CreateReceiver(call.ArgAt<string>(0), call.ArgAt<ServiceBusReceiverOptions>(1)));
        ServiceBusSender sender = Substitute.For<ServiceBusSender>();
        sender.SendMessageAsync(Arg.Any<ServiceBusMessage>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new ServiceBusException("Injected send failure", ServiceBusFailureReason.QuotaExceeded));
        failing.CreateSender(Arg.Any<string>()).Returns(sender);
        await using WebApplicationFactory<Program> factory = fixture.CreateFactory(
            new Dictionary<string, string?> { ["Explorer:McpEnabled"] = "true" },
            builder => builder.ConfigureTestServices(services => services.AddSingleton(failing)));
        await using McpTestClient mcp = await McpTestClient.ConnectAsync(factory, CancellationToken);

        ResendToolResult result =
            await ResendAsync(mcp, new() { ["queue"] = "mcp-resend", ["messageId"] = "rdl-fail-1" });

        ResendToolOutcome outcome = result.Outcomes.ShouldHaveSingleItem();
        (outcome.SequenceNumber, outcome.Status, outcome.OriginalMessageId).ShouldBe((dead["rdl-fail-1"], "failed",
            "rdl-fail-1"));
        outcome.Error.ShouldNotBeNull().ShouldContain("Injected send failure");
        result.Resent.ShouldBe(0);
        await using McpTestClient check = await ConnectAsync();
        (await IdsAsync(check, "dead-letter")).ShouldContain("rdl-fail-1");
    }

    [Fact]
    public async Task ResendDeadLetter_is_refused_on_a_session_queue()
    {
        await using McpTestClient mcp = await ConnectAsync();

        CallToolResult result = await mcp.CallAsync("resend_dead_letter",
            new Dictionary<string, object?> { ["queue"] = "mcp-peek-sessions", ["messageId"] = "any" },
            CancellationToken);

        McpTestClient.ErrorText(result).ShouldStartWith("mcp-peek-sessions requires sessions;");
    }

    [Theory]
    [InlineData("none",
        "Give one selector: messageId, sequenceNumber, or bodyField with bodyValue. peek_messages with subQueue dead-letter shows them.")]
    [InlineData("two", "Give only one selector: messageId, sequenceNumber, or bodyField with bodyValue.")]
    [InlineData("field", "bodyValue is required together with bodyField.")]
    [InlineData("path", "bodyField must be a dot-separated path of property names, such as order.id.")]
    public async Task ResendDeadLetter_names_a_wrong_selector(string error, string message)
    {
        Dictionary<string, object?> arguments = error switch
        {
            "none" => new() { ["queue"] = "mcp-resend" },
            "two" => new() { ["queue"] = "mcp-resend", ["messageId"] = "a", ["sequenceNumber"] = 5 },
            "field" => new() { ["queue"] = "mcp-resend", ["bodyField"] = "order.id" },
            _ => new() { ["queue"] = "mcp-resend", ["bodyField"] = "order..id", ["bodyValue"] = "x" }
        };
        await using McpTestClient mcp = await ConnectAsync();

        McpTestClient.ErrorText(await mcp.CallAsync("resend_dead_letter", arguments, CancellationToken))
            .ShouldBe(message);
    }

    [Fact]
    public async Task ResendDeadLetter_logs_no_selector_value_or_body_with_the_level_at_trace()
    {
        const string bodyMarker = "rdl-body-marker-8e3f";
        const string idMarker = "rdl-id-marker-2c7a";
        await DeadLetterAsync(Queue, [(idMarker, $$"""{"secret":"{{bodyMarker}}"}""")]);
        CapturingLoggerProvider capture = new();
        await using WebApplicationFactory<Program> factory = SendMessageTests.TraceFactory(fixture, capture);
        await using McpTestClient mcp = await McpTestClient.ConnectAsync(factory, CancellationToken);

        ResendToolResult byField = await ResendAsync(mcp,
            new() { ["queue"] = "mcp-resend", ["bodyField"] = "secret", ["bodyValue"] = bodyMarker });
        ResendToolResult byMissingId =
            await ResendAsync(mcp, new() { ["queue"] = "mcp-resend", ["messageId"] = idMarker + "-none" });

        byField.Resent.ShouldBe(1);
        byMissingId.NotFound.ShouldBeTrue();
        capture.Entries.ShouldContain(entry => entry.Message.Contains("resend_dead_letter"));
        capture.Entries.ShouldNotContain(entry => entry.Text.Contains(bodyMarker) || entry.Text.Contains(idMarker));
    }

    /// <summary>
    /// Empties the active sub-queue, sends the messages, dead-letters them and waits until a peek sees them in the
    /// dead-letter queue. Returns their sequence numbers by message ID.
    /// </summary>
    private Task<Dictionary<string, long>> DeadLetterAsync(EntityAddress queue, params string[] messageIds)
    {
        return DeadLetterAsync(queue, [.. messageIds.Select(id => (id, $$"""{"id":"{{id}}"}"""))]);
    }

    private async Task<Dictionary<string, long>> DeadLetterAsync(EntityAddress queue,
        IReadOnlyList<(string Id, string Body)> messages)
    {
        IMessageService service = fixture.Factory.Services.GetRequiredService<IMessageService>();
        await service.PurgeAsync(queue, SubQueueKind.Main, CancellationToken);
        await using (ServiceBusSender sender = fixture.Client.CreateSender(queue.QueueOrTopic))
        {
            await sender.SendMessagesAsync(messages.Select(message =>
                    new ServiceBusMessage(message.Body) { MessageId = message.Id, ContentType = "application/json" }),
                CancellationToken);
        }

        await using (ServiceBusReceiver receiver = fixture.Client.CreateReceiver(queue.QueueOrTopic))
        {
            for (int i = 0; i < messages.Count; i++)
            {
                ServiceBusReceivedMessage received =
                    await receiver.ReceiveMessageAsync(EmulatorFixture.ReceiveWait, CancellationToken);
                await receiver.DeadLetterMessageAsync(received, "validation-failed", "test dead-letter",
                    CancellationToken);
            }
        }

        DateTimeOffset until = DateTimeOffset.UtcNow.AddSeconds(10);
        while (true)
        {
            IReadOnlyList<MessageSummary> dead = await service.PeekAsync(queue, SubQueueKind.DeadLetter, null, 1000,
                CancellationToken);
            Dictionary<string, long> found = dead.Where(message => messages.Any(sent => sent.Id == message.MessageId))
                .ToDictionary(message => message.MessageId, message => message.SequenceNumber);
            if (found.Count == messages.Count)
            {
                return found;
            }

            DateTimeOffset.UtcNow.ShouldBeLessThan(until, "the dead letters did not show up");
            await Task.Delay(TimeSpan.FromMilliseconds(300), CancellationToken);
        }
    }

    private async Task<ResendToolResult> ResendAsync(McpTestClient mcp, Dictionary<string, object?> arguments)
    {
        return McpTestClient.Read<ResendToolResult>(
            await mcp.CallAsync("resend_dead_letter", arguments, CancellationToken));
    }

    private async Task<IReadOnlyList<string>> IdsAsync(McpTestClient mcp, string subQueue)
    {
        PeekResult page = McpTestClient.Read<PeekResult>(await mcp.CallAsync("peek_messages",
            new Dictionary<string, object?> { ["queue"] = "mcp-resend", ["subQueue"] = subQueue, ["maxCount"] = 100 },
            CancellationToken));
        return [.. page.Messages.Select(message => message.MessageId)];
    }

    /// <summary>
    /// Counts the messages with the ID in a subscription of mcp-write-topic, waiting up to 10 seconds for the
    /// expected count: topic messages reach subscriptions asynchronously.
    /// </summary>
    private async Task<int> WaitForIdsAsync(McpTestClient mcp, string subscription, string messageId, int expected)
    {
        DateTimeOffset until = DateTimeOffset.UtcNow.AddSeconds(10);
        while (true)
        {
            PeekResult page = McpTestClient.Read<PeekResult>(await mcp.CallAsync("peek_messages",
                new Dictionary<string, object?>
                    { ["topic"] = "mcp-write-topic", ["subscription"] = subscription, ["maxCount"] = 100 },
                CancellationToken));
            int count = page.Messages.Count(message => message.MessageId == messageId);
            if (count >= expected || DateTimeOffset.UtcNow > until)
            {
                return count;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(300), CancellationToken);
        }
    }

    private Task<McpTestClient> ConnectAsync()
    {
        return McpTestClient.ConnectAsync(fixture.McpFactory, CancellationToken);
    }
}
