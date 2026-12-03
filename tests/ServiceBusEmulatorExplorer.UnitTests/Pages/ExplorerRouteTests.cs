using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using ServiceBusEmulatorExplorer.Components.Pages;
using ServiceBusEmulatorExplorer.Components.Shared;
using ServiceBusEmulatorExplorer.Models;

namespace ServiceBusEmulatorExplorer.UnitTests.Pages;

/// <summary>
/// Runs the app's real route table through the framework router.
/// </summary>
public sealed class ExplorerRouteTests : ExplorerComponentTest
{
    [Theory]
    [InlineData("queues/orders", "orders", false)]
    [InlineData("queues/orders/dead-letter", "orders", true)]
    [InlineData("queues/dead-letter", "dead-letter", false)]
    [InlineData("queues/dead-letter/dead-letter", "dead-letter", true)]
    [InlineData("queues/orders%2Fdead-letter", "orders/dead-letter", false)]
    [InlineData("queues/orders%2Fdead-letter/dead-letter", "orders/dead-letter", true)]
    [InlineData("queues/a%2Fb", "a/b", false)]
    public void Queue_urls_reach_the_right_queue_and_tab(string url, string queue, bool deadLetter)
    {
        IRenderedComponent<Router> router = RenderRouterAt(url);

        IRenderedComponent<Explorer> page = router.FindComponent<Explorer>();
        page.Instance.QueueName.ShouldBe(queue);
        page.Instance.TopicName.ShouldBeNull();
        page.Instance.DeadLetterTab.ShouldBe(deadLetter);
    }

    [Theory]
    [InlineData("topics/events/subscriptions/all", "events", "all", false)]
    [InlineData("topics/events/subscriptions/all/dead-letter", "events", "all", true)]
    [InlineData("topics/events/subscriptions/dead-letter", "events", "dead-letter", false)]
    [InlineData("topics/events/subscriptions/dead-letter/dead-letter", "events", "dead-letter", true)]
    [InlineData("topics/a%2Fb/subscriptions/all%2Fdead-letter/dead-letter", "a/b", "all/dead-letter", true)]
    public void Subscription_urls_reach_the_right_subscription_and_tab(string url, string topic, string subscription,
        bool deadLetter)
    {
        IRenderedComponent<Router> router = RenderRouterAt(url);

        IRenderedComponent<Explorer> page = router.FindComponent<Explorer>();
        page.Instance.TopicName.ShouldBe(topic);
        page.Instance.SubscriptionName.ShouldBe(subscription);
        page.Instance.DeadLetterTab.ShouldBe(deadLetter);
    }

    [Theory]
    [InlineData("queues/orders/active")]
    [InlineData("queues/orders/dead-letter/more")]
    [InlineData("topics/events/subscriptions/all/scheduled")]
    public void Any_other_last_segment_is_the_not_found_page(string url)
    {
        IRenderedComponent<Router> router = RenderRouterAt(url);

        router.FindComponents<Explorer>().ShouldBeEmpty();
        router.FindComponents<NotFound>().Count.ShouldBe(1);
    }

    [Fact]
    public void Switching_between_the_tab_routes_keeps_the_page_and_its_loaded_grids()
    {
        EntityAddress queue = EntityAddress.ForQueue("orders");
        IRenderedComponent<Router> router = RenderRouterAt("queues/orders");
        Explorer page = router.FindComponent<Explorer>().Instance;
        IReadOnlyList<MessageGrid> grids = router.FindComponents<MessageGrid>().Select(grid => grid.Instance).ToList();
        router.WaitForAssertion(() =>
            Messages.Received(1).PeekAsync(queue, SubQueueKind.DeadLetter, null, 25, Arg.Any<CancellationToken>()));

        NavigationManager navigation = Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo("queues/orders/dead-letter");
        router.WaitForAssertion(() => router.FindComponent<Explorer>().Instance.DeadLetterTab.ShouldBeTrue());
        navigation.NavigateTo("queues/orders");
        router.WaitForAssertion(() => router.FindComponent<Explorer>().Instance.DeadLetterTab.ShouldBeFalse());

        router.FindComponent<Explorer>().Instance.ShouldBeSameAs(page);
        router.FindComponents<MessageGrid>().Select(grid => grid.Instance).ShouldBe(grids);
        Messages.Received(1).PeekAsync(queue, SubQueueKind.Main, null, 25, Arg.Any<CancellationToken>());
        Messages.Received(1).PeekAsync(queue, SubQueueKind.DeadLetter, null, 25, Arg.Any<CancellationToken>());
    }

    private IRenderedComponent<Router> RenderRouterAt(string url)
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo(url);
        UseRenderer();
        return Render<Router>(parameters => parameters
            .Add(router => router.AppAssembly, typeof(Explorer).Assembly)
            .Add(router => router.NotFoundPage, typeof(NotFound))
            .Add(router => router.Found, routeData => builder =>
            {
                builder.OpenComponent<RouteView>(0);
                builder.AddAttribute(1, nameof(RouteView.RouteData), routeData);
                builder.CloseComponent();
            }));
    }
}
