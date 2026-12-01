using Microsoft.Extensions.DependencyInjection;
using ServiceBusEmulatorExplorer.IntegrationTests.Fixtures;
using ServiceBusEmulatorExplorer.Models;
using ServiceBusEmulatorExplorer.Services;

namespace ServiceBusEmulatorExplorer.IntegrationTests.Entities;

[Collection(EmulatorCollection.Name)]
public sealed class NamespaceTests(EmulatorFixture fixture, ITestContextAccessor testContextAccessor)
{
    private IEntityService Entities => fixture.Factory.Services.GetRequiredService<IEntityService>();

    [Fact]
    public async Task Namespace_name_comes_from_the_admin_api()
    {
        CancellationToken cancellationToken = testContextAccessor.Current.CancellationToken;

        string name = await Entities.GetNamespaceNameAsync(cancellationToken);

        name.ShouldBe("sbemulatorns");
    }

    [Fact]
    public async Task Namespace_default_time_to_live_is_read_for_queues_and_subscriptions()
    {
        CancellationToken cancellationToken = testContextAccessor.Current.CancellationToken;

        TimeSpan queue =
            await Entities.GetDefaultTimeToLiveAsync(EntityAddress.ForQueue("detail-expiring"), cancellationToken);
        TimeSpan subscription = await Entities.GetDefaultTimeToLiveAsync(
            EntityAddress.ForSubscription("dlq-topic", "dlq-subscription"), cancellationToken);

        queue.ShouldBe(TimeSpan.FromSeconds(5));
        subscription.ShouldBe(TimeSpan.FromHours(1));
    }
}
