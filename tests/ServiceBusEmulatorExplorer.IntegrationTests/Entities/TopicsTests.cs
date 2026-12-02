using Microsoft.Extensions.DependencyInjection;
using ServiceBusEmulatorExplorer.IntegrationTests.Fixtures;
using ServiceBusEmulatorExplorer.Models;
using ServiceBusEmulatorExplorer.Services;

namespace ServiceBusEmulatorExplorer.IntegrationTests.Entities;

[Collection(EmulatorCollection.Name)]
public sealed class TopicsTests(EmulatorFixture fixture, ITestContextAccessor testContextAccessor)
{
    private IEntityService Entities => fixture.Factory.Services.GetRequiredService<IEntityService>();

    [Fact]
    public async Task Topics_list_every_configured_topic()
    {
        CancellationToken cancellationToken = testContextAccessor.Current.CancellationToken;

        IReadOnlyList<TopicSummary> topics = await Entities.GetTopicsAsync(cancellationToken);

        topics.Select(topic => topic.Name).Order().ShouldBe(EmulatorConfig.TopicNames.Order());
        topics.ShouldAllBe(topic => topic.Status == "Active" && topic.MaxSizeInMegabytes > 0);
    }

    [Fact]
    public async Task Topics_subscription_count_is_computed_by_listing_subscriptions()
    {
        CancellationToken cancellationToken = testContextAccessor.Current.CancellationToken;

        IReadOnlyList<TopicSummary> topics = await Entities.GetTopicsAsync(cancellationToken);

        topics.Single(topic => topic.Name == "topics-three").SubscriptionCount.ShouldBe(3);
        topics.Single(topic => topic.Name == "fixture-topic").SubscriptionCount.ShouldBe(1);
    }
}
