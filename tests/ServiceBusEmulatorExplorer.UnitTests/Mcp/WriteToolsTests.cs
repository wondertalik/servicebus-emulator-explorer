using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ModelContextProtocol.Server;
using NSubstitute;
using ServiceBusEmulatorExplorer.Mcp;
using ServiceBusEmulatorExplorer.Mcp.Models;
using ServiceBusEmulatorExplorer.Models;
using ServiceBusEmulatorExplorer.Services;

namespace ServiceBusEmulatorExplorer.UnitTests.Mcp;

public sealed class WriteToolsTests(ITestContextAccessor testContextAccessor)
{
    private readonly IMessageService _messages = Substitute.For<IMessageService>();

    private CancellationToken CancellationToken => testContextAccessor.Current.CancellationToken;

    [Theory]
    [InlineData(false, new[]
    {
        "list_entities", "peek_messages", "send_message", "purge", "resend_dead_letter", "dead_letter_message"
    })]
    [InlineData(true, new[] { "list_entities", "peek_messages" })]
    public void McpReadOnly_server_options_hold_the_write_tools_only_when_not_read_only(bool readOnly,
        string[] expected)
    {
        ServiceCollection services = new();
        services.AddLogging();
        services.AddSingleton(Options.Create(TestOptions.Explorer(readOnly)));
        services.AddExplorerMcp();
        using ServiceProvider provider = services.BuildServiceProvider();

        McpServerOptions options = provider.GetRequiredService<IOptions<McpServerOptions>>().Value;

        options.ToolCollection.ShouldNotBeNull().PrimitiveNames.ShouldBe(expected, ignoreOrder: true);
    }

    [Fact]
    public void Write_tool_names_come_from_the_attributes()
    {
        WriteTools.Names.ShouldContain("send_message");
    }

    [Fact]
    public async Task SendMessage_maps_every_argument_onto_the_outgoing_message()
    {
        OutgoingMessage? captured = null;
        _messages.SendAsync(SendTarget.Queue("orders"), Arg.Do<OutgoingMessage>(message => captured = message),
            Arg.Any<CancellationToken>()).Returns(new SentMessage("m-1", 42));

        SendResult result = await Tools().SendMessageAsync(
            queue: "orders", body: "{}", subject: "s", messageId: "m-1", correlationId: "c", sessionId: "cart-1",
            replyTo: "replies", to: "billing", replyToSessionId: "reply-cart-1",
            applicationProperties: Properties("""{"text":"a","count":3,"number":2.5,"flag":false}"""),
            timeToLiveSeconds: 90, scheduledEnqueueTimeUtc: "2026-12-02T10:30:00+01:00",
            cancellationToken: CancellationToken);

        captured.ShouldNotBeNull();
        captured.Body.ShouldBe("{}");
        captured.ContentType.ShouldBe("application/json");
        (captured.Subject, captured.MessageId, captured.CorrelationId, captured.SessionId)
            .ShouldBe(("s", "m-1", "c", "cart-1"));
        (captured.ReplyTo, captured.To, captured.ReplyToSessionId).ShouldBe(("replies", "billing", "reply-cart-1"));
        captured.ApplicationProperties.ShouldBe(new Dictionary<string, object>
        {
            ["text"] = "a", ["count"] = 3L, ["number"] = 2.5d, ["flag"] = false
        });
        captured.TimeToLive.ShouldBe(TimeSpan.FromSeconds(90));
        captured.ScheduledEnqueueTime.ShouldBe(new DateTimeOffset(2026, 12, 2, 9, 30, 0, TimeSpan.Zero));
        result.ShouldBe(new SendResult("queue orders", "m-1", 42, captured.ScheduledEnqueueTime));
    }

    [Theory]
    [InlineData("1.0", 1.0)]
    [InlineData("1e2", 100.0)]
    public async Task SendMessage_sends_a_number_with_a_fraction_or_an_exponent_as_a_double(string json,
        double expected)
    {
        OutgoingMessage? captured = null;
        _messages.SendAsync(SendTarget.Queue("orders"), Arg.Do<OutgoingMessage>(message => captured = message),
            Arg.Any<CancellationToken>()).Returns(new SentMessage("m-1", null));

        await Tools().SendMessageAsync(queue: "orders", body: "{}",
            applicationProperties: Properties($$"""{"ratio":{{json}}}"""), cancellationToken: CancellationToken);

        captured.ShouldNotBeNull();
        captured.ApplicationProperties["ratio"].ShouldBeOfType<double>().ShouldBe(expected);
    }

    [Fact]
    public async Task SendMessage_to_a_topic_keeps_a_given_content_type()
    {
        OutgoingMessage? captured = null;
        _messages.SendAsync(SendTarget.Topic("events"), Arg.Do<OutgoingMessage>(message => captured = message),
            Arg.Any<CancellationToken>()).Returns(new SentMessage("generated", null));

        SendResult result = await Tools().SendMessageAsync(topic: "events", body: "hello", contentType: "text/plain",
            cancellationToken: CancellationToken);

        captured!.ContentType.ShouldBe("text/plain");
        captured.TimeToLive.ShouldBeNull();
        result.ShouldBe(new SendResult("topic events", "generated", null, null));
    }

    [Theory]
    [InlineData(null, null, "{}", "queue", "Give queue or topic to send to. list_entities shows the names.")]
    [InlineData("orders", "events", "{}", "queue", "Give either queue or topic, not both.")]
    [InlineData("orders", null, null, "body", "body is required: the message body as text.")]
    public async Task SendMessage_validates_its_arguments_before_calling_the_service(string? queue, string? topic,
        string? body, string argument, string message)
    {
        ToolArgumentException exception = await Should.ThrowAsync<ToolArgumentException>(() =>
            Tools().SendMessageAsync(queue: queue, topic: topic, body: body, cancellationToken: CancellationToken));

        (exception.Argument, exception.Message).ShouldBe((argument, message));
        await _messages.DidNotReceive().SendAsync(Arg.Any<SendTarget>(), Arg.Any<OutgoingMessage>(),
            Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(false, false, true, null)]
    [InlineData(true, false, false,
        "The purge was stopped; messages it had received but not removed come back once their lock is released or expires.")]
    [InlineData(false, true, false,
        "The emulator stopped handing out messages that a peek still finds. Call purge again to remove the rest.")]
    public async Task McpPurge_reports_whether_the_purge_was_complete(bool cancelled, bool incomplete, bool complete,
        string? note)
    {
        EntityAddress dead = EntityAddress.ForSubscription("events", "all");
        _messages.PurgeAsync(dead, SubQueueKind.DeadLetter, Arg.Any<CancellationToken>())
            .Returns(new PurgeResult(7, cancelled, incomplete));

        PurgeToolResult result = await Tools().PurgeAsync(topic: "events", subscription: "all",
            subQueue: "dead-letter", cancellationToken: CancellationToken);

        result.ShouldBe(new PurgeToolResult("topic events subscription all", "dead-letter", 7, complete, note));
    }

    [Fact]
    public async Task McpPurge_that_stopped_on_an_error_is_not_complete_and_says_how_many_were_removed()
    {
        EntityAddress orders = EntityAddress.ForQueue("orders");
        _messages.PurgeAsync(orders, SubQueueKind.Main, Arg.Any<CancellationToken>())
            .Returns(new PurgeResult(40, false, false, "Connection lost"));

        PurgeToolResult result = await Tools().PurgeAsync(queue: "orders", subQueue: "active",
            cancellationToken: CancellationToken);

        result.ShouldBe(new PurgeToolResult("queue orders", "active", 40, false,
            "The purge stopped on an error after removing 40 (Connection lost). Call purge again to remove the rest."));
    }

    [Fact]
    public async Task ResendDeadLetter_that_stopped_on_an_error_keeps_the_outcomes_and_says_so()
    {
        EntityAddress orders = EntityAddress.ForQueue("orders");
        _messages.ResendDeadLettersAsync(orders, Arg.Any<MessageSelector>(), true, MessageIdMode.Automatic,
                Arg.Any<CancellationToken>())
            .Returns(new ResendSelection(
                new ResendResult(
                    [
                        new ResendOutcome(3, ResendStatus.Resent),
                        new ResendOutcome(4, ResendStatus.NotProcessed, "stopped before this message")
                    ],
                    Error: "Connection lost"),
                5, [3, 4], new Dictionary<long, string> { [3] = "m-3", [4] = "m-4" }, false));

        ResendToolResult result = await Tools().ResendDeadLetterAsync(queue: "orders", bodyField: "k",
            bodyValue: "v", allMatches: true, cancellationToken: CancellationToken);

        result.Resent.ShouldBe(1);
        result.Note.ShouldBe(
            "The re-send stopped on an error (Connection lost). The outcomes say what was done; the dead letters " +
            "with status notProcessed were not sent. Call again to re-send them.");
        result.Outcomes.ShouldBe(
        [
            new ResendToolOutcome(3, "resent", "m-3", null, null),
            new ResendToolOutcome(4, "notProcessed", "m-4", null, "stopped before this message")
        ]);
    }

    [Fact]
    public async Task ResendDeadLetter_with_messages_it_could_not_receive_says_they_can_be_re_sent_again()
    {
        EntityAddress orders = EntityAddress.ForQueue("orders");
        _messages.ResendDeadLettersAsync(orders, Arg.Any<MessageSelector>(), true, MessageIdMode.Automatic,
                Arg.Any<CancellationToken>())
            .Returns(new ResendSelection(
                new ResendResult(
                [
                    new ResendOutcome(3, ResendStatus.Resent),
                    new ResendOutcome(4, ResendStatus.NotProcessed, "still dead-lettered"),
                    new ResendOutcome(5, ResendStatus.NotFound)
                ]),
                5, [3, 4, 5], new Dictionary<long, string>(), false));

        ResendToolResult result = await Tools().ResendDeadLetterAsync(queue: "orders", bodyField: "k",
            bodyValue: "v", allMatches: true, cancellationToken: CancellationToken);

        result.Note.ShouldBe(
            "1 selected dead letter was not processed (status notProcessed); each outcome's error says why. Call " +
            "again to re-send.");
    }

    [Fact]
    public async Task McpPurge_without_subQueue_never_calls_the_service()
    {
        ToolArgumentException exception = await Should.ThrowAsync<ToolArgumentException>(() =>
            Tools().PurgeAsync(queue: "orders", cancellationToken: CancellationToken));

        exception.Argument.ShouldBe("subQueue");
        await _messages.DidNotReceive().PurgeAsync(Arg.Any<EntityAddress>(), Arg.Any<SubQueueKind>(),
            Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(null, MessageIdMode.Automatic, "automatic")]
    [InlineData(true, MessageIdMode.New, "new")]
    [InlineData(false, MessageIdMode.Keep, "keep")]
    public async Task ResendMessageId_maps_the_three_states_of_newMessageId(bool? newMessageId, MessageIdMode mode,
        string name)
    {
        EntityAddress orders = EntityAddress.ForQueue("orders");
        _messages.ResendDeadLettersAsync(orders, Arg.Any<MessageSelector>(), false, mode,
                Arg.Any<CancellationToken>())
            .Returns(new ResendSelection(
                new ResendResult([new ResendOutcome(3, ResendStatus.DroppedAsDuplicate, "dropped")]),
                5, [3], new Dictionary<long, string> { [3] = "m-3" }, mode == MessageIdMode.New));

        ResendToolResult result = await Tools().ResendDeadLetterAsync(queue: "orders", messageId: "m-3",
            newMessageId: newMessageId, cancellationToken: CancellationToken);

        result.MessageIdMode.ShouldBe(name);
        result.NewMessageIds.ShouldBe(mode == MessageIdMode.New);
        result.Outcomes.ShouldBe([new ResendToolOutcome(3, "droppedAsDuplicate", "m-3", null, "dropped")]);
        result.Resent.ShouldBe(0);
    }

    [Fact]
    public async Task ResendDeadLetter_validates_the_selector_before_calling_the_service()
    {
        await Should.ThrowAsync<ToolArgumentException>(() =>
            Tools().ResendDeadLetterAsync(queue: "orders", cancellationToken: CancellationToken));

        await _messages.DidNotReceive().ResendDeadLettersAsync(Arg.Any<EntityAddress>(), Arg.Any<MessageSelector>(),
            Arg.Any<bool>(), Arg.Any<MessageIdMode>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("2026-12-02T10:30:00Z")]
    [InlineData("2026-12-02T10:30Z")]
    [InlineData("2026-12-02T10:30:00.000Z")]
    [InlineData("2026-12-02T10:30:00.0000000+00:00")]
    [InlineData("2026-12-02T12:30:00+02:00")]
    [InlineData("2026-12-02T05:00:00-05:30")]
    public void UtcTime_reads_iso_times_with_an_offset_as_utc(string value)
    {
        ToolArguments.UtcTime("scheduledEnqueueTimeUtc", value)
            .ShouldBe(new DateTimeOffset(2026, 12, 2, 10, 30, 0, TimeSpan.Zero));
    }

    [Theory]
    [InlineData("10:30")]
    [InlineData("12/02/2026")]
    [InlineData("2026-12-02")]
    [InlineData("2026-12-02 10:30:00")]
    [InlineData("2026-12-02T10:30:00")]
    [InlineData("2026-12-02 10:30:00Z")]
    [InlineData("2026-12-02T10:30:00 Z")]
    [InlineData(" 2026-12-02T10:30:00Z")]
    [InlineData("2026-12-02T10:30:00+0200")]
    [InlineData("2026-13-02T10:30:00Z")]
    [InlineData("2026-12-02T25:30:00Z")]
    [InlineData("Wed, 02 Dec 2026 10:30:00 GMT")]
    [InlineData("tomorrow")]
    [InlineData("")]
    public void UtcTime_refuses_anything_but_iso_8601_with_an_offset_naming_the_format(string value)
    {
        ToolArgumentException exception = Should.Throw<ToolArgumentException>(() =>
            ToolArguments.UtcTime("scheduledEnqueueTimeUtc", value));

        exception.Argument.ShouldBe("scheduledEnqueueTimeUtc");
        exception.Message.ShouldBe(
            "scheduledEnqueueTimeUtc must be an ISO 8601 time with Z or an offset, in the form " +
            "yyyy-MM-ddTHH:mm:ssZ or yyyy-MM-ddTHH:mm:ss+hh:mm, for example 2026-12-02T10:30:00Z.");
    }

    /// <summary>
    /// Wire values: renaming an enum member must not change them.
    /// </summary>
    [Theory]
    [InlineData(MessageIdMode.Automatic, "automatic")]
    [InlineData(MessageIdMode.New, "new")]
    [InlineData(MessageIdMode.Keep, "keep")]
    public void ResendToolResult_names_the_message_id_modes_explicitly(MessageIdMode mode, string name)
    {
        ResendToolResult.MessageIdModeName(mode).ShouldBe(name);
    }

    [Fact]
    public void ResendToolResult_names_every_message_id_mode()
    {
        Enum.GetValues<MessageIdMode>().Select(ResendToolResult.MessageIdModeName)
            .ShouldBe(["automatic", "new", "keep"]);
    }

    [Fact]
    public void Properties_refuse_null_naming_the_key()
    {
        ToolArgumentException exception = Should.Throw<ToolArgumentException>(() =>
            ToolArguments.Properties("applicationProperties", Properties("""{"missing":null}""")));

        exception.Message.ShouldBe("applicationProperties value of \"missing\" must be a string, number or boolean.");
    }

    [Fact]
    public void Properties_refuse_objects_and_arrays_naming_only_the_key()
    {
        ToolArgumentException exception = Should.Throw<ToolArgumentException>(() =>
            ToolArguments.Properties("applicationProperties", Properties("""{"list":["secret-value"]}""")));

        exception.Message.ShouldBe("applicationProperties value of \"list\" must be a string, number or boolean.");
        exception.Message.ShouldNotContain("secret-value");
    }

    [Fact]
    public void Invalid_json_refusal_gives_the_position_and_never_quotes_the_body()
    {
        WriteRefusedException refused = Should.Throw<WriteRefusedException>(() =>
            WriteGuard.Validate(new OutgoingMessage { Body = "{\"a\": secretvalue}" }));

        refused.Message.ShouldBe("The body is not valid JSON (line 1, byte 7). Fix it or change the content type.");
    }

    [Fact]
    public async Task DeadLetterMessage_passes_the_default_reason_and_no_description()
    {
        EntityAddress orders = EntityAddress.ForQueue("orders");
        _messages.DeadLetterAsync(orders, Arg.Any<MessageSelector>(), false, Arg.Any<string>(), Arg.Any<string?>(),
                Arg.Any<CancellationToken>())
            .Returns(new DeadLetterSelection(
                new DeadLetterResult([new DeadLetterOutcome(4, DeadLetterStatus.DeadLettered)], [], null), 3, [4],
                new Dictionary<long, string> { [4] = "order-4" }));

        DeadLetterToolResult result = await Tools().DeadLetterMessageAsync(queue: "orders", sequenceNumber: 4,
            description: " ", cancellationToken: CancellationToken);

        await _messages.Received(1).DeadLetterAsync(orders, Arg.Any<MessageSelector>(), false,
            "DeadLetteredByExplorer", null, Arg.Any<CancellationToken>());
        (result.Entity, result.DeadLettered, result.NotFound, result.Scanned, result.ForwardedTo, result.Note)
            .ShouldBe(("queue orders", 1, false, 3, null, null));
        result.Matches.ShouldBe([4]);
        result.Released.ShouldBeEmpty();
        result.Outcomes.ShouldBe([new DeadLetterToolOutcome(4, "deadLettered", "order-4", null)]);
    }

    [Fact]
    public async Task DeadLetterMessage_notes_released_messages_and_the_forwarding_target()
    {
        _messages.DeadLetterAsync(Arg.Any<EntityAddress>(), Arg.Any<MessageSelector>(), Arg.Any<bool>(),
                Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(new DeadLetterSelection(
                new DeadLetterResult(
                [
                    new DeadLetterOutcome(4, DeadLetterStatus.DeadLettered),
                    new DeadLetterOutcome(5, DeadLetterStatus.NotProcessed, "Not received, and still in the queue.")
                ], [9], "orders-failed"),
                6, [4, 5], new Dictionary<long, string> { [4] = "order-4", [5] = "order-5" }));

        DeadLetterToolResult result = await Tools().DeadLetterMessageAsync(queue: "orders", bodyField: "kind",
            bodyValue: "a", allMatches: true, reason: "TestReason", cancellationToken: CancellationToken);

        (result.DeadLettered, result.ForwardedTo).ShouldBe((1, "orders-failed"));
        result.Released.ShouldBe([9]);
        result.Outcomes.Select(outcome => outcome.Status).ShouldBe(["deadLettered", "notProcessed"]);
        result.Note.ShouldBe(
            "1 selected message was not processed (status notProcessed); each outcome's error says why. Call again. " +
            "The queue changed during the call: the messages in released were received without being selected and " +
            "put back at once, which raises their delivery count by one. " +
            "This entity forwards its dead-lettered messages to orders-failed; peek that entity to see them.");
    }

    [Theory]
    [InlineData(DeadLetterStatus.DeadLettered, "deadLettered")]
    [InlineData(DeadLetterStatus.NotFound, "notFound")]
    [InlineData(DeadLetterStatus.Failed, "failed")]
    [InlineData(DeadLetterStatus.NotProcessed, "notProcessed")]
    public void DeadLetter_status_names_on_the_wire_are_written_out(DeadLetterStatus status, string name)
    {
        DeadLetterToolOutcome.StatusName(status).ShouldBe(name);
    }

    private WriteTools Tools()
    {
        return new WriteTools(_messages, NullLogger<WriteTools>.Instance);
    }

    private static IReadOnlyDictionary<string, JsonElement> Properties(string json)
    {
        return JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json)!;
    }
}
