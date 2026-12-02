using System.Text;
using System.Text.Json;
using Azure.Messaging.ServiceBus;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using ServiceBusEmulatorExplorer.IntegrationTests.Fixtures;
using ServiceBusEmulatorExplorer.Mcp.Models;

namespace ServiceBusEmulatorExplorer.IntegrationTests.Mcp;

[Collection(EmulatorCollection.Name)]
public sealed class PeekMessagesTests(EmulatorFixture fixture, ITestContextAccessor testContextAccessor)
{
    private CancellationToken CancellationToken => testContextAccessor.Current.CancellationToken;

    /// <summary>
    /// R16: the result has a real output schema, and a body that is arbitrary JSON, text or bytes goes through it.
    /// </summary>
    [Fact]
    public async Task PeekMessages_returns_the_three_body_forms_through_the_output_schema()
    {
        byte[] binary = [0xFF, 0x00, 0xC3, 0x28, 0x01];
        await SendAsync("mcp-peek-forms",
            new ServiceBusMessage("""{"order":{"id":"mcp-peek-forms-1","lines":[1,2.5,true,null]}}""")
                { MessageId = "mcp-peek-forms-json", ContentType = "application/json" },
            new ServiceBusMessage("plain text, ünïcode ✓") { MessageId = "mcp-peek-forms-text" },
            new ServiceBusMessage(new BinaryData(binary)) { MessageId = "mcp-peek-forms-binary" });

        await using McpTestClient mcp = await ConnectAsync();
        McpClientTool tool = (await mcp.Client.ListToolsAsync(cancellationToken: CancellationToken))
            .Single(item => item.Name == "peek_messages");
        CallToolResult call = await mcp.CallAsync("peek_messages",
            new Dictionary<string, object?> { ["queue"] = "mcp-peek-forms" }, CancellationToken);
        JsonElement structured = McpTestClient.Structured(call);
        PeekResult result = structured.Deserialize<PeekResult>(JsonSerializerOptions.Web)!;

        JsonElement schema = tool.ProtocolTool.OutputSchema.ShouldNotBeNull();
        schema.GetProperty("type").GetString().ShouldBe("object");
        schema.GetProperty("properties").TryGetProperty("messages", out _).ShouldBeTrue();
        result.Messages.Select(message => message.MessageId)
            .ShouldBe(["mcp-peek-forms-json", "mcp-peek-forms-text", "mcp-peek-forms-binary"]);
        JsonElement json = structured.GetProperty("messages")[0].GetProperty("bodyJson");
        json.GetProperty("order").GetProperty("lines")[1].GetDouble().ShouldBe(2.5);
        result.Messages[0].BodyText.ShouldBeNull();
        result.Messages[0].BodyBase64.ShouldBeNull();
        result.Messages[1].BodyText.ShouldBe("plain text, ünïcode ✓");
        result.Messages[1].BodyJson.ShouldBeNull();
        result.Messages[2].BodyBase64.ShouldBe(Convert.ToBase64String(binary));
        result.Messages[2].BodyBytes.ShouldBe(5);
        result.Messages.ShouldAllBe(message => !message.BodyTruncated);
    }

    [Fact]
    public async Task PeekMessages_returns_every_field_and_leaves_delivery_counts_unchanged()
    {
        ServiceBusMessage sent = new("""{"id":"mcp-peek-fields-1"}""")
        {
            MessageId = "mcp-peek-fields-1",
            ContentType = "application/json",
            Subject = "order-created",
            CorrelationId = "mcp-peek-fields-correlation",
            TimeToLive = TimeSpan.FromMinutes(30),
            ApplicationProperties = { ["customer"] = "c-104", ["attempt"] = 2 }
        };
        await SendAsync("mcp-peek-fields", sent);
        await using McpTestClient mcp = await ConnectAsync();

        PeekResult first = await PeekAsync(mcp, new() { ["queue"] = "mcp-peek-fields" });
        PeekResult second = await PeekAsync(mcp, new() { ["queue"] = "mcp-peek-fields" });

        PeekedMessage message = first.Messages.ShouldHaveSingleItem();
        first.Entity.ShouldBe("queue mcp-peek-fields");
        first.SubQueue.ShouldBe("active");
        message.MessageId.ShouldBe("mcp-peek-fields-1");
        message.State.ShouldBe("Active");
        message.ContentType.ShouldBe("application/json");
        message.Subject.ShouldBe("order-created");
        message.CorrelationId.ShouldBe("mcp-peek-fields-correlation");
        message.TimeToLive.ShouldBe(TimeSpan.FromMinutes(30));
        message.EnqueuedTime.ShouldBeGreaterThan(DateTimeOffset.UtcNow.AddMinutes(-10));
        message.ApplicationProperties.ShouldBe(new Dictionary<string, string>
            { ["customer"] = "c-104", ["attempt"] = "2" });
        message.SequenceNumber.ShouldBeGreaterThan(0);
        message.DeliveryCount.ShouldBe(0);
        second.Messages.ShouldHaveSingleItem().DeliveryCount.ShouldBe(0);
        first.NextSequenceNumber.ShouldBeNull();
    }

    [Fact]
    public async Task PeekMessages_cuts_a_200_kb_body_at_maxBodyBytes_on_a_character_boundary()
    {
        string body = "{\"text\":\"" + new string('é', 100_000) + "\"}";
        await SendAsync("mcp-peek-truncated", new ServiceBusMessage(body) { MessageId = "mcp-peek-truncated-1" });
        await using McpTestClient mcp = await ConnectAsync();

        PeekedMessage message = (await PeekAsync(mcp, new() { ["queue"] = "mcp-peek-truncated" }))
            .Messages.ShouldHaveSingleItem();
        PeekedMessage larger =
            (await PeekAsync(mcp, new() { ["queue"] = "mcp-peek-truncated", ["maxBodyBytes"] = 1001 }))
            .Messages.ShouldHaveSingleItem();

        message.BodyTruncated.ShouldBeTrue();
        message.BodyBytes.ShouldBe(Encoding.UTF8.GetByteCount(body));
        message.BodyJson.ShouldBeNull();
        message.BodyText.ShouldNotBeNull();
        // 9 ASCII bytes, then two-byte characters: byte 16384 is inside one, so the cut backs off by one byte.
        Encoding.UTF8.GetByteCount(message.BodyText).ShouldBe(16_383);
        body.ShouldStartWith(message.BodyText);
        // Byte 1001 starts a character, so nothing is backed off.
        Encoding.UTF8.GetByteCount(larger.BodyText!).ShouldBe(1001);
        body.ShouldStartWith(larger.BodyText!);
    }

    /// <summary>
    /// The result serializer stops at depth 64 and the result nests the body further, so a deeper body is text.
    /// </summary>
    [Fact]
    public async Task PeekMessages_returns_json_nested_48_deep_as_json_and_deeper_as_text()
    {
        string within = Nested(48);
        string beyond = Nested(60);
        string far = Nested(200);
        await SendAsync("mcp-peek-truncated",
            new ServiceBusMessage(within) { MessageId = "mcp-peek-nested-48" },
            new ServiceBusMessage(beyond) { MessageId = "mcp-peek-nested-60" },
            new ServiceBusMessage(far) { MessageId = "mcp-peek-nested-200" });
        try
        {
            await using McpTestClient mcp = await ConnectAsync();

            CallToolResult call = await mcp.CallAsync("peek_messages",
                new Dictionary<string, object?> { ["queue"] = "mcp-peek-truncated", ["maxCount"] = 100 },
                CancellationToken);

            call.IsError.ShouldNotBe(true);
            string text = call.Content.OfType<TextContentBlock>().ShouldHaveSingleItem().Text;
            using JsonDocument parsed = JsonDocument.Parse(text, new JsonDocumentOptions { MaxDepth = 512 });
            Dictionary<string, JsonElement> byId = parsed.RootElement.GetProperty("messages").EnumerateArray()
                .ToDictionary(message => message.GetProperty("messageId").GetString()!);
            byId["mcp-peek-nested-48"].GetProperty("bodyJson").GetRawText().ShouldBe(within);
            byId["mcp-peek-nested-48"].GetProperty("bodyText").ValueKind.ShouldBe(JsonValueKind.Null);
            byId["mcp-peek-nested-60"].GetProperty("bodyText").GetString().ShouldBe(beyond);
            byId["mcp-peek-nested-60"].GetProperty("bodyJson").ValueKind.ShouldBe(JsonValueKind.Null);
            byId["mcp-peek-nested-200"].GetProperty("bodyText").GetString().ShouldBe(far);
        }
        finally
        {
            // Leaves the queue as the other tests of this class expect it.
            await using ServiceBusReceiver drain = fixture.Client.CreateReceiver("mcp-peek-truncated",
                new ServiceBusReceiverOptions { ReceiveMode = ServiceBusReceiveMode.ReceiveAndDelete });
            while ((await drain.ReceiveMessagesAsync(10, TimeSpan.FromSeconds(2), CancellationToken.None)).Count > 0)
            {
            }
        }
    }

    private static string Nested(int depth)
    {
        return string.Concat(Enumerable.Repeat("{\"a\":", depth - 1)) + "{}" + new string('}', depth - 1);
    }

    [Fact]
    public async Task PeekMessages_pages_with_nextSequenceNumber()
    {
        await SendAsync("mcp-peek-paging", [
            .. Enumerable.Range(1, 5).Select(i =>
                new ServiceBusMessage($"page {i}") { MessageId = $"mcp-peek-paging-{i}" })
        ]);
        await using McpTestClient mcp = await ConnectAsync();

        PeekResult first = await PeekAsync(mcp, new() { ["queue"] = "mcp-peek-paging", ["maxCount"] = 2 });
        PeekResult second = await PeekAsync(mcp,
            new()
            {
                ["queue"] = "mcp-peek-paging", ["maxCount"] = 2, ["fromSequenceNumber"] = first.NextSequenceNumber
            });
        PeekResult last = await PeekAsync(mcp,
            new()
            {
                ["queue"] = "mcp-peek-paging", ["maxCount"] = 2, ["fromSequenceNumber"] = second.NextSequenceNumber
            });

        first.Messages.Select(m => m.MessageId).ShouldBe(["mcp-peek-paging-1", "mcp-peek-paging-2"]);
        second.Messages.Select(m => m.MessageId).ShouldBe(["mcp-peek-paging-3", "mcp-peek-paging-4"]);
        last.Messages.Select(m => m.MessageId).ShouldBe(["mcp-peek-paging-5"]);
        first.NextSequenceNumber.ShouldBe(second.Messages[0].SequenceNumber);
        last.NextSequenceNumber.ShouldBeNull();
    }

    [Fact]
    public async Task PeekMessages_reads_the_dead_letter_sub_queue_with_reason_description_and_source()
    {
        await SendAsync("mcp-peek-dlq", new ServiceBusMessage("{}") { MessageId = "mcp-peek-dlq-1" });
        await using (ServiceBusReceiver receiver = fixture.Client.CreateReceiver("mcp-peek-dlq"))
        {
            ServiceBusReceivedMessage received =
                await receiver.ReceiveMessageAsync(EmulatorFixture.ReceiveWait, CancellationToken);
            await receiver.DeadLetterMessageAsync(received, "validation-failed", "postal code missing",
                CancellationToken);
        }

        await using McpTestClient mcp = await ConnectAsync();
        PeekResult result = await PeekAsync(mcp, new() { ["queue"] = "mcp-peek-dlq", ["subQueue"] = "dead-letter" });
        PeekResult active = await PeekAsync(mcp, new() { ["queue"] = "mcp-peek-dlq" });

        PeekedMessage message = result.Messages.ShouldHaveSingleItem();
        result.SubQueue.ShouldBe("dead-letter");
        message.MessageId.ShouldBe("mcp-peek-dlq-1");
        message.DeadLetterReason.ShouldBe("validation-failed");
        message.DeadLetterErrorDescription.ShouldBe("postal code missing");
        active.Messages.ShouldBeEmpty();
    }

    [Fact]
    public async Task PeekMessages_works_on_a_session_queue_without_a_session()
    {
        await SendAsync("mcp-peek-sessions",
            new ServiceBusMessage("one") { MessageId = "mcp-peek-sessions-1", SessionId = "cart-1" },
            new ServiceBusMessage("two") { MessageId = "mcp-peek-sessions-2", SessionId = "cart-2" });
        await using McpTestClient mcp = await ConnectAsync();

        PeekResult result = await PeekAsync(mcp, new() { ["queue"] = "mcp-peek-sessions" });

        result.Messages.Select(m => (m.MessageId, m.SessionId))
            .ShouldBe([("mcp-peek-sessions-1", "cart-1"), ("mcp-peek-sessions-2", "cart-2")]);
    }

    [Theory]
    [InlineData("subQueue", "deadletter", "subQueue must be active or dead-letter.")]
    [InlineData("maxCount", 0, "maxCount must be between 1 and 100.")]
    [InlineData("maxCount", 101, "maxCount must be between 1 and 100.")]
    [InlineData("maxBodyBytes", 0, "maxBodyBytes must be between 1 and 262144.")]
    [InlineData("maxBodyBytes", 262145, "maxBodyBytes must be between 1 and 262144.")]
    [InlineData("fromSequenceNumber", -1, "fromSequenceNumber must not be negative.")]
    public async Task PeekMessages_refuses_an_argument_out_of_range_naming_it(string argument, object value,
        string message)
    {
        await using McpTestClient mcp = await ConnectAsync();

        CallToolResult result = await mcp.CallAsync("peek_messages",
            new Dictionary<string, object?> { ["queue"] = "mcp-peek-forms", [argument] = value }, CancellationToken);

        McpTestClient.ErrorText(result).ShouldBe(message);
    }

    [Fact]
    public async Task PeekMessages_names_a_missing_entity_and_an_unknown_one()
    {
        await using McpTestClient mcp = await ConnectAsync();

        CallToolResult missing = await mcp.CallAsync("peek_messages", new Dictionary<string, object?>(),
            CancellationToken);
        CallToolResult unknown = await mcp.CallAsync("peek_messages",
            new Dictionary<string, object?> { ["queue"] = "no-such-queue" }, CancellationToken);

        McpTestClient.ErrorText(missing)
            .ShouldStartWith("Give the entity: queue, or topic together with subscription.");
        McpTestClient.ErrorText(unknown).ShouldStartWith("That queue, topic or subscription does not exist");
    }

    [Fact]
    public async Task PeekMessages_tool_is_read_only_with_optional_arguments()
    {
        await using McpTestClient mcp = await ConnectAsync();

        McpClientTool tool = (await mcp.Client.ListToolsAsync(cancellationToken: CancellationToken))
            .Single(item => item.Name == "peek_messages");

        ToolAnnotations annotations = tool.ProtocolTool.Annotations.ShouldNotBeNull();
        annotations.ReadOnlyHint.ShouldBe(true);
        annotations.DestructiveHint.ShouldBe(false);
        annotations.IdempotentHint.ShouldBe(true);
        annotations.OpenWorldHint.ShouldBe(false);
        tool.JsonSchema.GetProperty("properties").EnumerateObject().Select(property => property.Name).ShouldBe(
            ["queue", "topic", "subscription", "subQueue", "maxCount", "fromSequenceNumber", "maxBodyBytes"],
            ignoreOrder: true);
        tool.JsonSchema.TryGetProperty("required", out JsonElement required).ShouldBeFalse(
            required.ValueKind == JsonValueKind.Array ? required.ToString() : "");
    }

    [Fact]
    public async Task PeekMessages_logs_no_body_and_no_property_value_with_the_level_at_trace()
    {
        const string bodyMarker = "body-marker-9a7c2e41";
        const string propertyMarker = "property-marker-51d0b3f8";
        await SendAsync("mcp-peek-logs", new ServiceBusMessage($$"""{"secret":"{{bodyMarker}}"}""")
        {
            MessageId = "mcp-peek-logs-1",
            ContentType = "application/json",
            ApplicationProperties = { ["note"] = propertyMarker }
        });
        CapturingLoggerProvider capture = new();
        await using WebApplicationFactory<Program> factory = fixture.CreateFactory(new Dictionary<string, string?>
        {
            ["Explorer:McpEnabled"] = "true",
            ["Logging:LogLevel:Default"] = "Trace",
            ["Logging:LogLevel:ModelContextProtocol"] = "Trace",
            ["Logging:LogLevel:ModelContextProtocol.Server.McpServer"] = "Trace",
            ["Logging:Capture:LogLevel:ModelContextProtocol.Server.McpServer"] = "Trace"
        }, builder => builder.ConfigureLogging(logging => logging.AddProvider(capture)));
        await using McpTestClient mcp = await McpTestClient.ConnectAsync(factory, CancellationToken);

        PeekResult result = await PeekAsync(mcp, new() { ["queue"] = "mcp-peek-logs" });

        result.Messages.ShouldHaveSingleItem().BodyJson!.Value.GetProperty("secret").GetString().ShouldBe(bodyMarker);
        capture.Entries.ShouldContain(entry => entry.Message.Contains("peek_messages"));
        capture.Entries.ShouldContain(entry => entry.Level == LogLevel.Trace);
        capture.Entries.ShouldNotContain(entry =>
            entry.Text.Contains(bodyMarker) || entry.Text.Contains(propertyMarker));
    }

    private async Task<PeekResult> PeekAsync(McpTestClient mcp, Dictionary<string, object?> arguments)
    {
        return McpTestClient.Read<PeekResult>(await mcp.CallAsync("peek_messages", arguments, CancellationToken));
    }

    private async Task SendAsync(string queue, params ServiceBusMessage[] messages)
    {
        await using ServiceBusSender sender = fixture.Client.CreateSender(queue);
        await sender.SendMessagesAsync(messages, CancellationToken);
    }

    private Task<McpTestClient> ConnectAsync()
    {
        return McpTestClient.ConnectAsync(fixture.McpFactory, CancellationToken);
    }
}
