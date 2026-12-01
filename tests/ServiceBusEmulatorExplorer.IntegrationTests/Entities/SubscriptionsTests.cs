using Azure.Messaging.ServiceBus;
using Bogus;
using Microsoft.Extensions.DependencyInjection;
using ServiceBusEmulatorExplorer.IntegrationTests.Fixtures;
using ServiceBusEmulatorExplorer.Models;
using ServiceBusEmulatorExplorer.Services;

namespace ServiceBusEmulatorExplorer.IntegrationTests.Entities;

[Collection(EmulatorCollection.Name)]
public sealed class SubscriptionsTests(EmulatorFixture fixture, ITestContextAccessor testContextAccessor)
{
    private readonly Faker _faker = new() { Random = new Randomizer(1501) };

    private IEntityService Entities => fixture.Factory.Services.GetRequiredService<IEntityService>();

    private IMessageService Messages => fixture.Factory.Services.GetRequiredService<IMessageService>();

    [Fact]
    public async Task Subscriptions_are_listed_with_their_rules()
    {
        CancellationToken cancellationToken = testContextAccessor.Current.CancellationToken;

        IReadOnlyList<SubscriptionSummary>? subscriptions =
            await Entities.GetSubscriptionsAsync("subs-topic", cancellationToken);

        subscriptions.ShouldNotBeNull();
        subscriptions.Select(subscription => subscription.Name).Order()
            .ShouldBe(EmulatorConfig.SubscriptionNames("subs-topic").Order());
        subscriptions.ShouldAllBe(subscription =>
            subscription.Status == "Active" && subscription.MaxDeliveryCount == 3 && !subscription.RequiresSession);
        Rules(subscriptions, "subs-all").ShouldBe([new RuleSummary("$Default", "True", "1=1", null)]);
        Rules(subscriptions, "subs-sql")
            .ShouldBe([new RuleSummary("priority-high", "Sql", "priority = 'high'", "SET routed = 'sql'")]);
        Rules(subscriptions, "subs-correlation")
            .ShouldBe([new RuleSummary("subject-order-created", "Correlation", "Subject = 'order-created'", null)]);
    }

    [Fact]
    public async Task Subscriptions_of_an_unknown_topic_are_null()
    {
        CancellationToken cancellationToken = testContextAccessor.Current.CancellationToken;

        IReadOnlyList<SubscriptionSummary>? subscriptions =
            await Entities.GetSubscriptionsAsync("no-such-topic", cancellationToken);

        subscriptions.ShouldBeNull();
    }

    [Fact]
    public async Task Subscriptions_counts_come_from_peeking_each_subscription()
    {
        CancellationToken cancellationToken = testContextAccessor.Current.CancellationToken;
        await using ServiceBusSender sender = fixture.Client.CreateSender("subs-topic");
        await sender.SendMessagesAsync(
            [
                Message("high", null), Message("high", "order-created"), Message("low", "order-created"),
                Message("low", null)
            ],
            cancellationToken);
        await using ServiceBusReceiver receiver = fixture.Client.CreateReceiver("subs-topic", "subs-all");
        ServiceBusReceivedMessage received =
            await receiver.ReceiveMessageAsync(EmulatorFixture.ReceiveWait, cancellationToken);
        await receiver.DeadLetterMessageAsync(received, "test-reason", cancellationToken: cancellationToken);

        MessageCounts all =
            await Messages.CountAsync(EntityAddress.ForSubscription("subs-topic", "subs-all"), cancellationToken);
        MessageCounts sql =
            await Messages.CountAsync(EntityAddress.ForSubscription("subs-topic", "subs-sql"), cancellationToken);
        MessageCounts correlation =
            await Messages.CountAsync(EntityAddress.ForSubscription("subs-topic", "subs-correlation"),
                cancellationToken);

        (all.Active.Value, all.DeadLetter.Value, all.Total.Value).ShouldBe((3, 1, 4));
        (sql.Active.Value, sql.DeadLetter.Value).ShouldBe((2, 0));
        (correlation.Active.Value, correlation.DeadLetter.Value).ShouldBe((2, 0));
    }

    private ServiceBusMessage Message(string priority, string? subject)
    {
        return new ServiceBusMessage(_faker.Lorem.Sentence())
        {
            Subject = subject,
            ApplicationProperties = { ["priority"] = priority }
        };
    }

    private static IReadOnlyList<RuleSummary> Rules(IReadOnlyList<SubscriptionSummary> subscriptions, string name)
    {
        return subscriptions.Single(subscription => subscription.Name == name).Rules;
    }
}
