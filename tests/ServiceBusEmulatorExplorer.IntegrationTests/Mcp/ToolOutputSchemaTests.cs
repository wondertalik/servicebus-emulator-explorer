using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using ServiceBusEmulatorExplorer.IntegrationTests.Fixtures;
using ServiceBusEmulatorExplorer.Models;
using ServiceBusEmulatorExplorer.Services;

namespace ServiceBusEmulatorExplorer.IntegrationTests.Mcp;

/// <summary>
/// Every tool's structured content against the output schema the tool advertises, as a client that validates it
/// checks it, in the cases where fields are null or lists are empty. All tests use <c>mcp-schema</c>.
/// </summary>
[Collection(EmulatorCollection.Name)]
public sealed class ToolOutputSchemaTests(EmulatorFixture fixture, ITestContextAccessor testContextAccessor)
{
    private const string QueueName = "mcp-schema";

    private static readonly EntityAddress Queue = EntityAddress.ForQueue(QueueName);

    private CancellationToken CancellationToken => testContextAccessor.Current.CancellationToken;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ListEntities_result_satisfies_its_output_schema(bool includeCounts)
    {
        JsonElement result = await CallAsync("list_entities", new() { ["includeCounts"] = includeCounts });

        JsonElement counts = result.GetProperty("queues").EnumerateArray()
            .Single(queue => queue.GetProperty("name").GetString() == QueueName).GetProperty("counts");
        counts.ValueKind.ShouldBe(includeCounts ? JsonValueKind.Object : JsonValueKind.Null);
    }

    [Fact]
    public async Task PeekMessages_of_an_empty_sub_queue_satisfies_its_output_schema_with_a_null_nextSequenceNumber()
    {
        await PurgeDirectAsync(SubQueueKind.DeadLetter);

        JsonElement result = await CallAsync("peek_messages",
            new() { ["queue"] = QueueName, ["subQueue"] = "dead-letter" });

        result.GetProperty("messages").GetArrayLength().ShouldBe(0);
        result.GetProperty("nextSequenceNumber").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task PeekMessages_of_a_message_without_optional_fields_satisfies_its_output_schema()
    {
        await DeadLetterSeeder.SeedAsync(fixture, Queue, [("schema-peek-1", "plain text, not JSON")],
            CancellationToken);

        JsonElement result = await CallAsync("peek_messages",
            new() { ["queue"] = QueueName, ["subQueue"] = "dead-letter", ["maxCount"] = 1 });

        JsonElement message = result.GetProperty("messages").EnumerateArray().ShouldHaveSingleItem();
        message.GetProperty("subject").ValueKind.ShouldBe(JsonValueKind.Null);
        message.GetProperty("sessionId").ValueKind.ShouldBe(JsonValueKind.Null);
        message.GetProperty("bodyJson").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task SendMessage_without_scheduling_satisfies_its_output_schema_with_null_schedule_fields()
    {
        JsonElement result = await CallAsync("send_message", new() { ["queue"] = QueueName, ["body"] = "{}" });

        result.GetProperty("sequenceNumber").ValueKind.ShouldBe(JsonValueKind.Null);
        result.GetProperty("scheduledEnqueueTimeUtc").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task SendMessage_scheduled_satisfies_its_output_schema()
    {
        string at = DateTimeOffset.UtcNow.AddMinutes(30).ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);

        JsonElement result = await CallAsync("send_message",
            new() { ["queue"] = QueueName, ["body"] = "{}", ["scheduledEnqueueTimeUtc"] = at });

        result.GetProperty("sequenceNumber").ValueKind.ShouldBe(JsonValueKind.Number);
    }

    [Fact]
    public async Task Purge_of_an_empty_sub_queue_satisfies_its_output_schema_with_a_null_note()
    {
        await PurgeDirectAsync(SubQueueKind.DeadLetter);

        JsonElement result = await CallAsync("purge", new() { ["queue"] = QueueName, ["subQueue"] = "dead-letter" });

        result.GetProperty("removed").GetInt32().ShouldBe(0);
        result.GetProperty("note").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task ResendDeadLetter_with_no_match_satisfies_its_output_schema()
    {
        await PurgeDirectAsync(SubQueueKind.DeadLetter);

        JsonElement result = await CallAsync("resend_dead_letter",
            new() { ["queue"] = QueueName, ["messageId"] = "schema-no-such-id" });

        result.GetProperty("notFound").GetBoolean().ShouldBeTrue();
        result.GetProperty("outcomes").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task ResendDeadLetter_of_a_missing_sequence_number_satisfies_its_output_schema()
    {
        await PurgeDirectAsync(SubQueueKind.DeadLetter);

        JsonElement result = await CallAsync("resend_dead_letter",
            new() { ["queue"] = QueueName, ["sequenceNumber"] = 999_999_999L });

        result.GetProperty("resent").GetInt32().ShouldBe(0);
    }

    [Fact]
    public async Task ResendDeadLetter_that_re_sends_satisfies_its_output_schema_with_null_outcome_fields()
    {
        await DeadLetterSeeder.SeedAsync(fixture, Queue, [("schema-resend-1", "{}")], CancellationToken);

        JsonElement result = await CallAsync("resend_dead_letter",
            new() { ["queue"] = QueueName, ["messageId"] = "schema-resend-1" });

        result.GetProperty("note").ValueKind.ShouldBe(JsonValueKind.Null);
        JsonElement outcome = result.GetProperty("outcomes").EnumerateArray().ShouldHaveSingleItem();
        outcome.GetProperty("status").GetString().ShouldBe("resent");
        outcome.GetProperty("newMessageId").ValueKind.ShouldBe(JsonValueKind.Null);
        outcome.GetProperty("error").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    /// <summary>
    /// Calls the tool and checks its structured content (and the text block mirroring it) against the output schema
    /// that tools/list gives for it.
    /// </summary>
    private async Task<JsonElement> CallAsync(string tool, Dictionary<string, object?> arguments)
    {
        await using McpTestClient mcp = await McpTestClient.ConnectAsync(fixture.McpFactory, CancellationToken);
        IList<McpClientTool> tools = await mcp.Client.ListToolsAsync(cancellationToken: CancellationToken);
        JsonElement schema = tools.Single(item => item.Name == tool).ProtocolTool.OutputSchema.ShouldNotBeNull();

        CallToolResult result = await mcp.CallAsync(tool, arguments, CancellationToken);

        JsonElement structured = McpTestClient.Structured(result);
        OutputSchema.Violations(schema, structured).ShouldBeEmpty(structured.GetRawText());
        return structured;
    }

    private Task PurgeDirectAsync(SubQueueKind subQueue)
    {
        return fixture.Factory.Services.GetRequiredService<IMessageService>()
            .PurgeAsync(Queue, subQueue, CancellationToken);
    }
}
