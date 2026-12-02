using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using ServiceBusEmulatorExplorer.Mcp;
using ServiceBusEmulatorExplorer.Mcp.Models;
using ServiceBusEmulatorExplorer.Models;
using ServiceBusEmulatorExplorer.Services;

namespace ServiceBusEmulatorExplorer.UnitTests.Mcp;

public sealed class EntityToolsTests(ITestContextAccessor testContextAccessor)
{
    private readonly IEntityService _entities = Substitute.For<IEntityService>();

    private readonly IMessageService _messages = Substitute.For<IMessageService>();

    private CancellationToken CancellationToken => testContextAccessor.Current.CancellationToken;

    [Fact]
    public async Task ListEntities_without_counts_never_peeks()
    {
        Arrange();

        EntityListResult result = await Tools().ListEntitiesAsync(includeCounts: false, CancellationToken);

        result.Queues.ShouldBe([new QueueEntry("orders", "Active", false, null)]);
        result.Topics.ShouldBeEmpty();
        await _messages.DidNotReceive().CountAsync(Arg.Any<EntityAddress>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ListEntities_counts_every_queue_and_subscription_one_at_a_time()
    {
        Arrange(true);
        _messages.CountAsync(EntityAddress.ForQueue("orders"), Arg.Any<CancellationToken>()).Returns(
            new MessageCounts(new MessageCount(1000, true), new MessageCount(2, false), MessageCount.Zero));
        _messages.CountAsync(EntityAddress.ForSubscription("events", "all"), Arg.Any<CancellationToken>()).Returns(
            new MessageCounts(new MessageCount(3, false), MessageCount.Zero, new MessageCount(1, false)));

        EntityListResult result = await Tools().ListEntitiesAsync(cancellationToken: CancellationToken);

        result.Queues.ShouldHaveSingleItem().Counts.ShouldBe(new EntityCounts(
            new CountValue(1000, true), new CountValue(2, false), new CountValue(0, false)));
        result.Topics.ShouldHaveSingleItem().Subscriptions.ShouldHaveSingleItem().Counts.ShouldBe(new EntityCounts(
            new CountValue(3, false), new CountValue(0, false), new CountValue(1, false)));
        await _messages.Received(2).CountAsync(Arg.Any<EntityAddress>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ListEntities_lists_a_topic_that_vanished_while_listing_with_no_subscriptions()
    {
        Arrange(true);
        _entities.GetSubscriptionsAsync("events", Arg.Any<CancellationToken>())
            .Returns((IReadOnlyList<SubscriptionSummary>?) null);

        EntityListResult result = await Tools().ListEntitiesAsync(includeCounts: false, CancellationToken);

        result.Topics.ShouldHaveSingleItem().Subscriptions.ShouldBeEmpty();
    }

    private void Arrange(bool withTopic = false)
    {
        _entities.GetQueuesAsync(Arg.Any<CancellationToken>())
            .Returns([new QueueSummary("orders", "Active", 100, false)]);
        IReadOnlyList<TopicSummary> topics = withTopic ? [new TopicSummary("events", "Active", 100, 1)] : [];
        _entities.GetTopicsAsync(Arg.Any<CancellationToken>()).Returns(topics);
        IReadOnlyList<SubscriptionSummary> subscriptions =
            [new SubscriptionSummary("events", "all", "Active", 3, false, [])];
        _entities.GetSubscriptionsAsync("events", Arg.Any<CancellationToken>()).Returns(subscriptions);
    }

    private EntityTools Tools()
    {
        return new EntityTools(_entities, _messages, NullLogger<EntityTools>.Instance);
    }
}
