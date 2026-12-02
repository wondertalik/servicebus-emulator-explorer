using System.Text.Json;
using Azure.Messaging.ServiceBus;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using ServiceBusEmulatorExplorer.IntegrationTests.Fixtures;
using ServiceBusEmulatorExplorer.Mcp.Models;

namespace ServiceBusEmulatorExplorer.IntegrationTests.Mcp;

[Collection(EmulatorCollection.Name)]
public sealed class ListEntitiesTests(EmulatorFixture fixture, ITestContextAccessor testContextAccessor)
{
    private CancellationToken CancellationToken => testContextAccessor.Current.CancellationToken;

    [Fact]
    public async Task ListEntities_returns_the_fixture_entities_with_counts_matching_what_was_sent()
    {
        await using (ServiceBusSender sender = fixture.Client.CreateSender("mcp-list-counts"))
        {
            for (int i = 1; i <= 4; i++)
            {
                await sender.SendMessageAsync(
                    new ServiceBusMessage($$"""{"n":{{i}}}""") { MessageId = $"mcp-list-counts-{i}" },
                    CancellationToken);
            }

            for (int i = 1; i <= 2; i++)
            {
                await sender.ScheduleMessageAsync(
                    new ServiceBusMessage("later") { MessageId = $"mcp-list-counts-scheduled-{i}" },
                    DateTimeOffset.UtcNow.AddMinutes(30), CancellationToken);
            }
        }

        await using (ServiceBusReceiver receiver = fixture.Client.CreateReceiver("mcp-list-counts"))
        {
            ServiceBusReceivedMessage received =
                await receiver.ReceiveMessageAsync(EmulatorFixture.ReceiveWait, CancellationToken);
            await receiver.DeadLetterMessageAsync(received, "test-reason", cancellationToken: CancellationToken);
        }

        await using (ServiceBusSender sender = fixture.Client.CreateSender("mcp-list-topic"))
        {
            await sender.SendMessagesAsync(
                [
                    new ServiceBusMessage("a") { MessageId = "mcp-list-topic-1" },
                    new ServiceBusMessage("b") { MessageId = "mcp-list-topic-2" }
                ],
                CancellationToken);
        }

        await using McpTestClient mcp = await ConnectAsync();
        EntityListResult result = McpTestClient.Read<EntityListResult>(
            await mcp.CallAsync("list_entities", new Dictionary<string, object?>(), CancellationToken));

        result.Queues.Select(queue => queue.Name).ShouldBe(EmulatorConfig.QueueNames, ignoreOrder: true);
        result.Topics.Select(topic => topic.Name).ShouldBe(EmulatorConfig.TopicNames, ignoreOrder: true);
        result.Queues.Single(queue => queue.Name == "mcp-list-counts").Counts.ShouldBe(new EntityCounts(
            new CountValue(3, false), new CountValue(2, false), new CountValue(1, false)));
        result.Queues.Single(queue => queue.Name == "resend-sessions").RequiresSession.ShouldBeTrue();
        TopicEntry topic = result.Topics.Single(item => item.Name == "mcp-list-topic");
        SubscriptionEntry subscription = topic.Subscriptions.ShouldHaveSingleItem();
        subscription.Name.ShouldBe("mcp-list-sub");
        subscription.Status.ShouldBe("Active");
        subscription.Counts!.Active.ShouldBe(new CountValue(2, false));
    }

    [Fact]
    public async Task ListEntities_reports_atLeast_when_a_queue_holds_more_than_the_cap()
    {
        await using (ServiceBusSender sender = fixture.Client.CreateSender("mcp-list-capped"))
        {
            int sent = 0;
            while (sent < 1005)
            {
                using ServiceBusMessageBatch batch = await sender.CreateMessageBatchAsync(CancellationToken);
                while (sent < 1005 && batch.TryAddMessage(new ServiceBusMessage("x")
                           { MessageId = $"mcp-list-capped-{sent}" }))
                {
                    sent++;
                }

                await sender.SendMessagesAsync(batch, CancellationToken);
            }
        }

        await using McpTestClient mcp = await ConnectAsync();
        EntityListResult result = McpTestClient.Read<EntityListResult>(
            await mcp.CallAsync("list_entities", new Dictionary<string, object?>(), CancellationToken));

        result.Queues.Single(queue => queue.Name == "mcp-list-capped").Counts!.Active
            .ShouldBe(new CountValue(1000, true));
    }

    [Fact]
    public async Task ListEntities_without_counts_lists_names_and_status_only()
    {
        await using McpTestClient mcp = await ConnectAsync();

        EntityListResult result = McpTestClient.Read<EntityListResult>(await mcp.CallAsync("list_entities",
            new Dictionary<string, object?> { ["includeCounts"] = false }, CancellationToken));

        result.Queues.ShouldNotBeEmpty();
        result.Queues.ShouldAllBe(queue => queue.Counts == null);
        result.Topics.SelectMany(topic => topic.Subscriptions).ShouldAllBe(subscription => subscription.Counts == null);
    }

    [Fact]
    public async Task ListEntities_result_uses_camel_case_fields()
    {
        await using McpTestClient mcp = await ConnectAsync();

        JsonElement structured = McpTestClient.Structured(await mcp.CallAsync("list_entities",
            new Dictionary<string, object?>(), CancellationToken));

        JsonElement queue = structured.GetProperty("queues")[0];
        queue.GetProperty("requiresSession").ValueKind.ShouldBeOneOf(JsonValueKind.True, JsonValueKind.False);
        queue.GetProperty("counts").GetProperty("deadLetter").GetProperty("atLeast").ValueKind
            .ShouldBeOneOf(JsonValueKind.True, JsonValueKind.False);
        structured.GetProperty("topics")[0].GetProperty("subscriptions").ValueKind.ShouldBe(JsonValueKind.Array);
    }

    [Fact]
    public async Task ListEntities_tool_sets_all_four_hints_and_has_input_and_output_schemas()
    {
        await using McpTestClient mcp = await ConnectAsync();

        McpClientTool tool = (await mcp.Client.ListToolsAsync(cancellationToken: CancellationToken))
            .Single(item => item.Name == "list_entities");

        ToolAnnotations annotations = tool.ProtocolTool.Annotations.ShouldNotBeNull();
        annotations.ReadOnlyHint.ShouldBe(true);
        annotations.DestructiveHint.ShouldBe(false);
        annotations.IdempotentHint.ShouldBe(true);
        annotations.OpenWorldHint.ShouldBe(false);
        tool.ProtocolTool.OutputSchema.ShouldNotBeNull();
        JsonElement input = tool.JsonSchema;
        input.GetProperty("properties").TryGetProperty("includeCounts", out _).ShouldBeTrue();
        (input.TryGetProperty("required", out JsonElement required)
            ? required.EnumerateArray().Select(item => item.GetString())
            : []).ShouldNotContain("includeCounts");
        tool.Description.ShouldContain("lower bounds");
        tool.Description.ShouldContain("local emulator only");
        tool.Description.ShouldContain("read-only mode the write tools");
    }

    private Task<McpTestClient> ConnectAsync()
    {
        return McpTestClient.ConnectAsync(fixture.McpFactory, CancellationToken);
    }
}
