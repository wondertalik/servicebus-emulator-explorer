using ServiceBusEmulatorExplorer.Mcp;
using ServiceBusEmulatorExplorer.Models;

namespace ServiceBusEmulatorExplorer.UnitTests.Mcp;

public sealed class ToolArgumentsTests
{
    [Fact]
    public void ToolArguments_queue_alone_is_a_queue()
    {
        ToolArguments.Entity(" orders ", null, null).ShouldBe(EntityAddress.ForQueue("orders"));
    }

    [Fact]
    public void ToolArguments_topic_with_subscription_is_a_subscription()
    {
        ToolArguments.Entity(null, "events", "all").ShouldBe(EntityAddress.ForSubscription("events", "all"));
    }

    [Theory]
    [InlineData(null, null, null, "queue",
        "Give the entity: queue, or topic together with subscription. list_entities shows the names.")]
    [InlineData("orders", "events", null, "queue", "Give either queue, or topic together with subscription, not both.")]
    [InlineData("orders", null, "all", "queue", "Give either queue, or topic together with subscription, not both.")]
    [InlineData("orders", "events", "all", "queue",
        "Give either queue, or topic together with subscription, not both.")]
    [InlineData(null, "events", null, "subscription",
        "subscription is required together with topic: messages live in a topic's subscriptions. list_entities shows them.")]
    [InlineData(null, null, "all", "topic", "topic is required together with subscription.")]
    [InlineData("", null, null, "queue", "queue must not be empty.")]
    [InlineData(null, " ", "all", "topic", "topic must not be empty.")]
    [InlineData(null, "events", "", "subscription", "subscription must not be empty.")]
    public void ToolArguments_wrong_entity_forms_name_the_argument(string? queue, string? topic, string? subscription,
        string argument, string message)
    {
        ToolArgumentException exception =
            Should.Throw<ToolArgumentException>(() => ToolArguments.Entity(queue, topic, subscription));

        exception.Argument.ShouldBe(argument);
        exception.Message.ShouldBe(message);
    }
}
