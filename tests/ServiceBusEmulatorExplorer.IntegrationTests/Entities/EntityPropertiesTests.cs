using Microsoft.Extensions.DependencyInjection;
using ServiceBusEmulatorExplorer.IntegrationTests.Fixtures;
using ServiceBusEmulatorExplorer.Models;
using ServiceBusEmulatorExplorer.Services;

namespace ServiceBusEmulatorExplorer.IntegrationTests.Entities;

/// <summary>
/// Reads settings only, so the entities used here can be shared with tests that send to them.
/// </summary>
[Collection(EmulatorCollection.Name)]
public sealed class EntityPropertiesTests(EmulatorFixture fixture, ITestContextAccessor testContextAccessor)
{
    // The emulator reports this window for every entity, whatever its config file says (PT20S here).
    private static readonly TimeSpan ReportedDuplicateDetectionWindow = TimeSpan.FromMinutes(10);

    private IEntityService Entities => fixture.Factory.Services.GetRequiredService<IEntityService>();

    [Fact]
    public async Task EntityProperties_of_a_queue_are_what_the_emulator_reports()
    {
        CancellationToken cancellationToken = testContextAccessor.Current.CancellationToken;

        EntityProperties properties =
            await Entities.GetPropertiesAsync(EntityAddress.ForQueue("detail-expiring"), cancellationToken);

        properties.ShouldBe(new EntityProperties
        {
            Kind = EntityKind.Queue,
            Status = "Active",
            LockDuration = TimeSpan.FromMinutes(1),
            MaxDeliveryCount = 5,
            DefaultMessageTimeToLive = TimeSpan.FromSeconds(5),
            DeadLetteringOnMessageExpiration = true,
            RequiresSession = false,
            ForwardTo = null,
            ForwardDeadLetteredMessagesTo = null,
            MaxSizeInMegabytes = properties.MaxSizeInMegabytes,
            RequiresDuplicateDetection = false,
            DuplicateDetectionHistoryTimeWindow = ReportedDuplicateDetectionWindow
        });
        properties.MaxSizeInMegabytes.ShouldNotBeNull().ShouldBeGreaterThan(0);
    }

    [Fact]
    public async Task EntityProperties_of_a_subscription_are_what_the_emulator_reports()
    {
        CancellationToken cancellationToken = testContextAccessor.Current.CancellationToken;

        EntityProperties properties = await Entities.GetPropertiesAsync(
            EntityAddress.ForSubscription("subs-topic", "subs-sql"), cancellationToken);

        properties.ShouldBe(new EntityProperties
        {
            Kind = EntityKind.Subscription,
            Status = "Active",
            LockDuration = TimeSpan.FromMinutes(1),
            MaxDeliveryCount = 3,
            DefaultMessageTimeToLive = TimeSpan.FromHours(1),
            DeadLetteringOnMessageExpiration = false,
            RequiresSession = false,
            ForwardTo = null,
            ForwardDeadLetteredMessagesTo = null
        });
    }

    [Fact]
    public async Task EntityProperties_of_a_topic_are_what_the_emulator_reports()
    {
        CancellationToken cancellationToken = testContextAccessor.Current.CancellationToken;

        EntityProperties? properties = await Entities.GetTopicPropertiesAsync("subs-topic", cancellationToken);

        properties.ShouldNotBeNull();
        properties.Kind.ShouldBe(EntityKind.Topic);
        properties.Status.ShouldBe("Active");
        properties.DefaultMessageTimeToLive.ShouldBe(TimeSpan.FromHours(1));
        properties.RequiresDuplicateDetection.ShouldBe(false);
        properties.DuplicateDetectionHistoryTimeWindow.ShouldBe(ReportedDuplicateDetectionWindow);
        properties.MaxSizeInMegabytes.ShouldNotBeNull().ShouldBeGreaterThan(0);
        properties.LockDuration.ShouldBeNull();
        properties.RequiresSession.ShouldBeNull();
    }

    [Fact]
    public async Task EntityProperties_of_an_unknown_topic_are_null()
    {
        CancellationToken cancellationToken = testContextAccessor.Current.CancellationToken;

        (await Entities.GetTopicPropertiesAsync("no-such-topic", cancellationToken)).ShouldBeNull();
    }
}
