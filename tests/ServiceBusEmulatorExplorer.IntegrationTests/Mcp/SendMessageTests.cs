using Azure.Messaging.ServiceBus;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Protocol;
using ServiceBusEmulatorExplorer.IntegrationTests.Fixtures;
using ServiceBusEmulatorExplorer.Mcp.Models;

namespace ServiceBusEmulatorExplorer.IntegrationTests.Mcp;

/// <summary>
/// <c>send_message</c> against <c>mcp-send</c> and <c>mcp-write-topic</c>. Every test uses its own message IDs and
/// asserts only on them.
/// </summary>
[Collection(EmulatorCollection.Name)]
public sealed class SendMessageTests(EmulatorFixture fixture, ITestContextAccessor testContextAccessor)
{
    private CancellationToken CancellationToken => testContextAccessor.Current.CancellationToken;

    [Fact]
    public async Task SendMessage_round_trips_every_field_through_peek_messages()
    {
        await using McpTestClient mcp = await ConnectAsync();

        SendResult sent = McpTestClient.Read<SendResult>(await mcp.CallAsync("send_message",
            new Dictionary<string, object?>
            {
                ["queue"] = "mcp-send",
                ["body"] = """{"order":"mcp-send-full"}""",
                ["subject"] = "order-created",
                ["messageId"] = "mcp-send-full-1",
                ["correlationId"] = "mcp-send-full-correlation",
                ["replyTo"] = "mcp-send-replies",
                ["to"] = "mcp-send-billing",
                ["replyToSessionId"] = "mcp-send-reply-session",
                ["applicationProperties"] = new Dictionary<string, object>
                    { ["customer"] = "c-7", ["attempt"] = 2, ["ratio"] = 0.5, ["urgent"] = true },
                ["timeToLiveSeconds"] = 600
            }, CancellationToken));

        sent.ShouldBe(new SendResult("queue mcp-send", "mcp-send-full-1", null, null));
        PeekedMessage message = await FindAsync(mcp, "mcp-send", "mcp-send-full-1");
        message.ContentType.ShouldBe("application/json");
        message.Subject.ShouldBe("order-created");
        message.CorrelationId.ShouldBe("mcp-send-full-correlation");
        message.TimeToLive.ShouldBe(TimeSpan.FromMinutes(10));
        // The SDK adds Diagnostic-Id when tracing is on; peek shows each sent value as invariant text.
        message.ApplicationProperties.ShouldContainKeyAndValue("customer", "c-7");
        message.ApplicationProperties.ShouldContainKeyAndValue("attempt", "2");
        message.ApplicationProperties.ShouldContainKeyAndValue("ratio", "0.5");
        message.ApplicationProperties.ShouldContainKeyAndValue("urgent", "True");
        message.BodyJson!.Value.GetProperty("order").GetString().ShouldBe("mcp-send-full");
        await using ServiceBusReceiver receiver = fixture.Client.CreateReceiver("mcp-send");
        ServiceBusReceivedMessage raw = (await receiver.PeekMessageAsync(message.SequenceNumber, CancellationToken))!;
        (raw.ReplyTo, raw.To, raw.ReplyToSessionId)
            .ShouldBe(("mcp-send-replies", "mcp-send-billing", "mcp-send-reply-session"));
        raw.ApplicationProperties["customer"].ShouldBeOfType<string>();
        raw.ApplicationProperties["attempt"].ShouldBeOfType<long>().ShouldBe(2L);
        raw.ApplicationProperties["ratio"].ShouldBeOfType<double>().ShouldBe(0.5d);
        raw.ApplicationProperties["urgent"].ShouldBeOfType<bool>().ShouldBeTrue();
    }

    [Fact]
    public async Task SendMessage_without_a_message_id_returns_the_generated_one()
    {
        await using McpTestClient mcp = await ConnectAsync();

        SendResult sent = McpTestClient.Read<SendResult>(await mcp.CallAsync("send_message",
            new Dictionary<string, object?>
                { ["queue"] = "mcp-send", ["body"] = "generated id", ["contentType"] = "text/plain" },
            CancellationToken));

        Guid.TryParse(sent.MessageId, out _).ShouldBeTrue();
        (await FindAsync(mcp, "mcp-send", sent.MessageId)).BodyText.ShouldBe("generated id");
    }

    [Fact]
    public async Task SendMessage_schedules_and_returns_the_sequence_number()
    {
        DateTimeOffset when = DateTimeOffset.UtcNow.AddMinutes(30);
        await using McpTestClient mcp = await ConnectAsync();

        SendResult sent = McpTestClient.Read<SendResult>(await mcp.CallAsync("send_message",
            new Dictionary<string, object?>
            {
                ["queue"] = "mcp-send", ["body"] = "{}", ["messageId"] = "mcp-send-scheduled-1",
                ["scheduledEnqueueTimeUtc"] = when.ToString("O")
            }, CancellationToken));

        long sequenceNumber = sent.SequenceNumber.ShouldNotBeNull();
        sent.ScheduledEnqueueTimeUtc.ShouldNotBeNull().ShouldBe(when, TimeSpan.FromSeconds(1));
        PeekedMessage message = await FindAsync(mcp, "mcp-send", "mcp-send-scheduled-1");
        message.SequenceNumber.ShouldBe(sequenceNumber);
        message.State.ShouldBe("Scheduled");
    }

    [Fact]
    public async Task SendMessage_to_a_topic_reaches_every_subscription()
    {
        await using McpTestClient mcp = await ConnectAsync();

        SendResult sent = McpTestClient.Read<SendResult>(await mcp.CallAsync("send_message",
            new Dictionary<string, object?>
                { ["topic"] = "mcp-write-topic", ["body"] = "{}", ["messageId"] = "mcp-send-topic-1" },
            CancellationToken));

        sent.Target.ShouldBe("topic mcp-write-topic");
        (await FindAsync(mcp, "mcp-write-topic", "mcp-send-topic-1", "mcp-write-a")).ShouldNotBeNull();
        (await FindAsync(mcp, "mcp-write-topic", "mcp-send-topic-1", "mcp-write-b")).ShouldNotBeNull();
    }

    [Theory]
    [InlineData("too-large", "The message is 307,236 bytes; the emulator accepts at most 262,144 bytes (256 KB).")]
    [InlineData("ttl", "The time to live must be more than 0 and at most 1 hour on the emulator.")]
    [InlineData("json", "The body is not valid JSON (line 1, byte 2). Fix it or change the content type.")]
    public async Task SendMessage_refuses_a_limit_before_the_broker_is_called(string limit, string message)
    {
        string messageId = $"mcp-send-refused-{limit}";
        Dictionary<string, object?> arguments = limit switch
        {
            "too-large" => new() { ["body"] = new string('x', 300 * 1024), ["contentType"] = "text/plain" },
            "ttl" => new() { ["body"] = "{}", ["timeToLiveSeconds"] = 7200 },
            _ => new() { ["body"] = "{not json" }
        };
        arguments["queue"] = "mcp-send";
        arguments["messageId"] = messageId;
        await using McpTestClient mcp = await ConnectAsync();

        CallToolResult result = await mcp.CallAsync("send_message", arguments, CancellationToken);

        McpTestClient.ErrorText(result).ShouldBe(message);
        (await AllAsync(mcp, "mcp-send")).ShouldNotContain(peeked => peeked.MessageId == messageId);
    }

    [Fact]
    public async Task SendMessage_refuses_a_session_queue_without_a_session_id()
    {
        await using McpTestClient mcp = await ConnectAsync();
        int before = (await AllAsync(mcp, "mcp-peek-sessions")).Count;

        CallToolResult result = await mcp.CallAsync("send_message",
            new Dictionary<string, object?> { ["queue"] = "mcp-peek-sessions", ["body"] = "{}" }, CancellationToken);

        McpTestClient.ErrorText(result).ShouldBe("Queue mcp-peek-sessions requires sessions; set a session ID.");
        (await AllAsync(mcp, "mcp-peek-sessions")).Count.ShouldBe(before);
    }

    [Theory]
    [InlineData("body", "body is required: the message body as text.")]
    [InlineData("both", "Give either queue or topic, not both.")]
    [InlineData("time",
        "scheduledEnqueueTimeUtc must be an ISO 8601 time with Z or an offset, in the form yyyy-MM-ddTHH:mm:ssZ or yyyy-MM-ddTHH:mm:ss+hh:mm, for example 2026-12-02T10:30:00Z.")]
    [InlineData("property", "applicationProperties value of \"nested\" must be a string, number or boolean.")]
    public async Task SendMessage_names_the_argument_that_is_wrong(string error, string message)
    {
        Dictionary<string, object?> arguments = error switch
        {
            "body" => new() { ["queue"] = "mcp-send" },
            "both" => new() { ["queue"] = "mcp-send", ["topic"] = "mcp-write-topic", ["body"] = "{}" },
            "time" => new() { ["queue"] = "mcp-send", ["body"] = "{}", ["scheduledEnqueueTimeUtc"] = "next tuesday" },
            _ => new()
            {
                ["queue"] = "mcp-send", ["body"] = "{}",
                ["applicationProperties"] = new Dictionary<string, object>
                    { ["nested"] = new Dictionary<string, object> { ["a"] = 1 } }
            }
        };
        await using McpTestClient mcp = await ConnectAsync();

        CallToolResult result = await mcp.CallAsync("send_message", arguments, CancellationToken);

        McpTestClient.ErrorText(result).ShouldBe(message);
    }

    [Fact]
    public async Task SendMessage_logs_no_body_property_value_or_message_id_with_the_level_at_trace()
    {
        const string bodyMarker = "send-body-marker-0c4e";
        const string propertyMarker = "send-property-marker-7d21";
        const string idMarker = "send-id-marker-3b85";
        CapturingLoggerProvider capture = new();
        await using WebApplicationFactory<Program> factory = TraceFactory(fixture, capture);
        await using McpTestClient mcp = await McpTestClient.ConnectAsync(factory, CancellationToken);

        CallToolResult result = await mcp.CallAsync("send_message", new Dictionary<string, object?>
        {
            ["queue"] = "mcp-send", ["body"] = $$"""{"secret":"{{bodyMarker}}"}""", ["messageId"] = idMarker,
            ["applicationProperties"] = new Dictionary<string, object> { ["note"] = propertyMarker }
        }, CancellationToken);
        CallToolResult refused = await mcp.CallAsync("send_message", new Dictionary<string, object?>
        {
            ["queue"] = "mcp-send", ["body"] = $"{{{bodyMarker}", ["messageId"] = idMarker + "-refused"
        }, CancellationToken);

        result.IsError.ShouldNotBe(true);
        refused.IsError.ShouldBe(true);
        capture.Entries.ShouldContain(entry => entry.Message.Contains("send_message"));
        capture.ShouldHaveCapturedAtTrace();
        capture.Entries.ShouldNotContain(entry =>
            entry.Text.Contains(bodyMarker) || entry.Text.Contains(propertyMarker) || entry.Text.Contains(idMarker));
    }

    /// <summary>
    /// An MCP-enabled app on the fixture's emulator with every log category at Trace.
    /// </summary>
    internal static WebApplicationFactory<Program> TraceFactory(EmulatorFixture fixture,
        CapturingLoggerProvider capture,
        Dictionary<string, string?>? extra = null,
        Action<IWebHostBuilder>? configure = null)
    {
        Dictionary<string, string?> settings = new(extra ?? [])
        {
            ["Explorer:McpEnabled"] = "true",
            ["Logging:LogLevel:Default"] = "Trace",
            ["Logging:LogLevel:ModelContextProtocol"] = "Trace",
            ["Logging:LogLevel:ModelContextProtocol.Server.McpServer"] = "Trace",
            ["Logging:Capture:LogLevel:ModelContextProtocol.Server.McpServer"] = "Trace"
        };
        return fixture.CreateFactory(settings, builder =>
        {
            builder.ConfigureLogging(logging => logging.AddProvider(capture));
            configure?.Invoke(builder);
        });
    }

    /// <summary>
    /// Waits up to 10 seconds: messages reach a topic's subscriptions asynchronously on the emulator.
    /// </summary>
    private async Task<PeekedMessage> FindAsync(McpTestClient mcp, string queueOrTopic, string messageId,
        string? subscription = null)
    {
        DateTimeOffset until = DateTimeOffset.UtcNow.AddSeconds(10);
        while (true)
        {
            IReadOnlyList<PeekedMessage> all = await AllAsync(mcp, queueOrTopic, subscription);
            if (all.SingleOrDefault(message => message.MessageId == messageId) is { } found)
            {
                return found;
            }

            DateTimeOffset.UtcNow.ShouldBeLessThan(until, $"{messageId} did not arrive");
            await Task.Delay(TimeSpan.FromMilliseconds(500), CancellationToken);
        }
    }

    private async Task<IReadOnlyList<PeekedMessage>> AllAsync(McpTestClient mcp, string queueOrTopic,
        string? subscription = null)
    {
        Dictionary<string, object?> arguments = subscription is null
            ? new() { ["queue"] = queueOrTopic, ["maxCount"] = 100 }
            : new() { ["topic"] = queueOrTopic, ["subscription"] = subscription, ["maxCount"] = 100 };
        return McpTestClient.Read<PeekResult>(await mcp.CallAsync("peek_messages", arguments, CancellationToken))
            .Messages;
    }

    private Task<McpTestClient> ConnectAsync()
    {
        return McpTestClient.ConnectAsync(fixture.McpFactory, CancellationToken);
    }
}
