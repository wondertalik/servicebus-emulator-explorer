using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;
using ModelContextProtocol.Protocol;
using ServiceBusEmulatorExplorer.IntegrationTests.Fixtures;
using ServiceBusEmulatorExplorer.Mcp.Models;
using ServiceBusEmulatorExplorer.Models;

namespace ServiceBusEmulatorExplorer.IntegrationTests.Mcp;

/// <summary>
/// The three message ID modes of <c>resend_dead_letter</c>. <c>mcp-resend-ids</c> has duplicate detection with a
/// 20-second window; <c>mcp-resend</c> has none. Every test uses its own message IDs.
/// </summary>
[Collection(EmulatorCollection.Name)]
public sealed class ResendMessageIdTests(EmulatorFixture fixture, ITestContextAccessor testContextAccessor)
{
    private static readonly EntityAddress Deduplicated = EntityAddress.ForQueue("mcp-resend-ids");

    private static readonly EntityAddress Plain = EntityAddress.ForQueue("mcp-resend");

    /// <summary>
    /// Longer than the 20-second duplicate detection window of the fixture's entities.
    /// </summary>
    private static readonly TimeSpan PastTheWindow = TimeSpan.FromSeconds(25);

    private CancellationToken CancellationToken => testContextAccessor.Current.CancellationToken;

    [Fact]
    public async Task ResendMessageId_automatic_on_a_duplicate_detection_queue_arrives_under_a_new_id()
    {
        Dictionary<string, long> dead = await SeedAsync(Deduplicated, "rmi-auto-1");
        await using McpTestClient mcp = await ConnectAsync();

        ResendToolResult result =
            await ResendAsync(mcp, new() { ["queue"] = "mcp-resend-ids", ["messageId"] = "rmi-auto-1" });

        (result.MessageIdMode, result.NewMessageIds).ShouldBe(("automatic", true));
        ResendToolOutcome outcome = result.Outcomes.ShouldHaveSingleItem();
        (outcome.SequenceNumber, outcome.Status, outcome.OriginalMessageId).ShouldBe((dead["rmi-auto-1"], "resent",
            "rmi-auto-1"));
        string newId = outcome.NewMessageId.ShouldNotBeNull();
        PeekedMessage copy =
            (await PeekAsync(mcp, "mcp-resend-ids", "active")).Single(message => message.MessageId == newId);
        copy.ApplicationProperties["OriginalMessageId"].ShouldBe("rmi-auto-1");
    }

    [Fact]
    public async Task ResendMessageId_false_inside_the_window_leaves_the_dead_letter_and_reports_the_drop()
    {
        Dictionary<string, long> dead = await SeedAsync(Deduplicated, "rmi-keep-inside-1");
        await using McpTestClient mcp = await ConnectAsync();

        ResendToolResult result = await ResendAsync(mcp,
            new() { ["queue"] = "mcp-resend-ids", ["messageId"] = "rmi-keep-inside-1", ["newMessageId"] = false });

        (result.MessageIdMode, result.NewMessageIds, result.Resent).ShouldBe(("keep", false, 0));
        ResendToolOutcome outcome = result.Outcomes.ShouldHaveSingleItem();
        (outcome.SequenceNumber, outcome.Status, outcome.NewMessageId).ShouldBe((dead["rmi-keep-inside-1"],
            "droppedAsDuplicate", null));
        outcome.Error.ShouldNotBeNull().ShouldStartWith(
            "The copy was not seen on the queue within 10 seconds: either the broker dropped it as a duplicate");
        outcome.Error.ShouldContain("or a consumer already received it");
        (await PeekAsync(mcp, "mcp-resend-ids", "dead-letter")).ShouldContain(message =>
            message.MessageId == "rmi-keep-inside-1");
        (await PeekAsync(mcp, "mcp-resend-ids", "active")).ShouldNotContain(message =>
            message.MessageId == "rmi-keep-inside-1");
    }

    /// <summary>
    /// The one test that waits for the duplicate detection window to pass.
    /// </summary>
    [Fact]
    public async Task ResendMessageId_false_after_the_window_re_sends_with_the_original_id()
    {
        Dictionary<string, long> dead = await SeedAsync(Deduplicated, "rmi-keep-after-1");
        await Task.Delay(PastTheWindow, CancellationToken);
        await using McpTestClient mcp = await ConnectAsync();

        ResendToolResult result = await ResendAsync(mcp,
            new() { ["queue"] = "mcp-resend-ids", ["messageId"] = "rmi-keep-after-1", ["newMessageId"] = false });

        result.Outcomes.ShouldBe([
            new ResendToolOutcome(dead["rmi-keep-after-1"], "resent", "rmi-keep-after-1", null, null)
        ]);
        (await PeekAsync(mcp, "mcp-resend-ids", "active")).ShouldContain(message =>
            message.MessageId == "rmi-keep-after-1");
        (await PeekAsync(mcp, "mcp-resend-ids", "dead-letter")).ShouldNotContain(message =>
            message.MessageId == "rmi-keep-after-1");
    }

    [Fact]
    public async Task ResendMessageId_true_gives_a_new_id_and_false_keeps_it_on_an_entity_without_detection()
    {
        await SeedAsync(Plain, "rmi-new-1", "rmi-kept-1");
        await using McpTestClient mcp = await ConnectAsync();

        ResendToolResult renewed = await ResendAsync(mcp,
            new() { ["queue"] = "mcp-resend", ["messageId"] = "rmi-new-1", ["newMessageId"] = true });
        ResendToolResult kept = await ResendAsync(mcp,
            new() { ["queue"] = "mcp-resend", ["messageId"] = "rmi-kept-1", ["newMessageId"] = false });

        (renewed.MessageIdMode, renewed.NewMessageIds).ShouldBe(("new", true));
        string newId = renewed.Outcomes.ShouldHaveSingleItem().NewMessageId.ShouldNotBeNull();
        newId.ShouldNotBe("rmi-new-1");
        (kept.MessageIdMode, kept.NewMessageIds).ShouldBe(("keep", false));
        kept.Outcomes.ShouldHaveSingleItem().Status.ShouldBe("resent");
        IReadOnlyList<PeekedMessage> active = await PeekAsync(mcp, "mcp-resend", "active");
        active.Single(message => message.MessageId == newId).ApplicationProperties["OriginalMessageId"]
            .ShouldBe("rmi-new-1");
        active.ShouldContain(message => message.MessageId == "rmi-kept-1");
    }

    [Fact]
    public async Task ResendMessageId_false_on_a_topic_with_duplicate_detection_is_refused_before_anything_is_touched()
    {
        await using McpTestClient mcp = await ConnectAsync();

        CallToolResult result = await mcp.CallAsync("resend_dead_letter", new Dictionary<string, object?>
        {
            ["topic"] = "resend-dedup-topic", ["subscription"] = "dedup-a", ["messageId"] = "rmi-topic-1",
            ["newMessageId"] = false
        }, CancellationToken);

        McpTestClient.ErrorText(result).ShouldBe(
            "Keeping the message ID is refused for topic resend-dedup-topic: it has duplicate detection, and a copy " +
            "sent to a topic cannot be checked by a peek, so the broker could drop it unseen. Leave newMessageId " +
            "out, or set it to true.");
    }

    [Fact]
    public async Task ResendMessageId_cancelled_by_the_client_leaves_every_message_in_exactly_one_place()
    {
        const int count = 60;
        string[] ids = [.. Enumerable.Range(1, count).Select(i => $"rmi-cancel-{i}")];
        await DeadLetterSeeder.SeedAsync(fixture, Plain,
            [.. ids.Select(id => (id, """{"batch":"rmi-cancel"}"""))], CancellationToken);
        CapturingLoggerProvider capture = new();
        ClientGivesUp givesUp = new();
        await using WebApplicationFactory<Program> factory =
            SendMessageTests.TraceFactory(fixture, capture, configure: givesUp.AddTo);
        await using McpTestClient mcp = await McpTestClient.ConnectAsync(factory, CancellationToken);
        using CancellationTokenSource leave = CancellationTokenSource.CreateLinkedTokenSource(CancellationToken);
        // The client gives up exactly when the first message was re-sent and 59 are left.
        // ReSharper disable once AccessToDisposedClosure
        givesUp.At(capture,
            entry => entry.Message.StartsWith("Re-send from ") && entry.Message.Contains("mcp-resend"), leave);

        Exception gaveUp = await Should.ThrowAsync<Exception>(() => mcp.CallAsync("resend_dead_letter",
            new Dictionary<string, object?>
            {
                ["queue"] = "mcp-resend", ["bodyField"] = "batch", ["bodyValue"] = "rmi-cancel", ["allMatches"] = true
            }, leave.Token));
        (gaveUp is OperationCanceledException or HttpRequestException).ShouldBeTrue(gaveUp.ToString());

        int resent = await ResentBeforeCancelAsync(capture);
        givesUp.ServerSawTheAbort.ShouldBeTrue();
        resent.ShouldBeInRange(1, count - 1);
        await using McpTestClient check = await ConnectAsync();
        HashSet<string> active =
            [.. (await PeekAsync(check, "mcp-resend", "active")).Select(m => m.MessageId).Where(ids.Contains)];
        HashSet<string> dead =
            [.. (await PeekAsync(check, "mcp-resend", "dead-letter")).Select(m => m.MessageId).Where(ids.Contains)];
        active.Count.ShouldBe(resent);
        active.Overlaps(dead).ShouldBeFalse();
        (active.Count + dead.Count).ShouldBe(count);
        // Nothing is left locked: the rest re-sends right away.
        ResendToolResult rest = await ResendAsync(check, new()
        {
            ["queue"] = "mcp-resend", ["bodyField"] = "batch", ["bodyValue"] = "rmi-cancel", ["allMatches"] = true
        });
        rest.Resent.ShouldBe(dead.Count);
    }

    private async Task<int> ResentBeforeCancelAsync(CapturingLoggerProvider capture)
    {
        DateTimeOffset until = DateTimeOffset.UtcNow.AddSeconds(60);
        while (true)
        {
            CapturedLog? line = capture.Entries.FirstOrDefault(entry =>
                entry.Message.StartsWith("Re-sent ") && entry.Message.Contains("mcp-resend"));
            if (line is not null)
            {
                line.Message.ShouldContain("cancelled before the rest");
                return int.Parse(Regex.Match(line.Message, @"^Re-sent (\d+) ").Groups[1].Value);
            }

            DateTimeOffset.UtcNow.ShouldBeLessThan(until, "the re-send never logged its outcome");
            await Task.Delay(TimeSpan.FromMilliseconds(200), CancellationToken);
        }
    }

    private Task<Dictionary<string, long>> SeedAsync(EntityAddress queue, params string[] ids)
    {
        return DeadLetterSeeder.SeedAsync(fixture, queue, [.. ids.Select(id => (id, $$"""{"id":"{{id}}"}"""))],
            CancellationToken);
    }

    private async Task<ResendToolResult> ResendAsync(McpTestClient mcp, Dictionary<string, object?> arguments)
    {
        return McpTestClient.Read<ResendToolResult>(await mcp.CallAsync("resend_dead_letter", arguments,
            CancellationToken));
    }

    private async Task<IReadOnlyList<PeekedMessage>> PeekAsync(McpTestClient mcp, string queue, string subQueue)
    {
        List<PeekedMessage> all = [];
        long? from = null;
        do
        {
            PeekResult page = McpTestClient.Read<PeekResult>(await mcp.CallAsync("peek_messages",
                new Dictionary<string, object?>
                    { ["queue"] = queue, ["subQueue"] = subQueue, ["maxCount"] = 100, ["fromSequenceNumber"] = from },
                CancellationToken));
            all.AddRange(page.Messages);
            from = page.NextSequenceNumber;
        } while (from is not null);

        return all;
    }

    private Task<McpTestClient> ConnectAsync()
    {
        return McpTestClient.ConnectAsync(fixture.McpFactory, CancellationToken);
    }
}
