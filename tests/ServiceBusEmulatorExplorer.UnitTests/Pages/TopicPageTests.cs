using Azure.Messaging.ServiceBus;
using Bunit;
using Microsoft.FluentUI.AspNetCore.Components;
using NSubstitute;
using ServiceBusEmulatorExplorer.Components.Pages;
using ServiceBusEmulatorExplorer.Components.Shared;
using ServiceBusEmulatorExplorer.Models;
using ServiceBusEmulatorExplorer.Services;

namespace ServiceBusEmulatorExplorer.UnitTests.Pages;

public sealed class TopicPageTests : ExplorerComponentTest
{
    [Fact]
    public void Subscriptions_are_listed_with_counts_and_their_rules()
    {
        Entities.GetSubscriptionsAsync("events", Arg.Any<CancellationToken>()).Returns(
        [
            new SubscriptionSummary("events", "high-priority", "Active", 3, false,
                [new RuleSummary("priority-high", "Sql", "priority = 'high'", "SET routed = 'sql'")]),
            new SubscriptionSummary("events", "all", "Active", 10, true,
                [new RuleSummary("$Default", "True", "1=1", null)])
        ]);
        Messages.CountAsync(EntityAddress.ForSubscription("events", "high-priority"), Arg.Any<CancellationToken>())
            .Returns(new MessageCounts(new MessageCount(4, false), MessageCount.Zero, new MessageCount(2, false)));

        IRenderedComponent<Topic>
            page = Render<Topic>(parameters => parameters.Add(topic => topic.TopicName, "events"));

        page.WaitForAssertion(() =>
        {
            page.Markup.ShouldContain("Subscriptions (2)");
            page.Find("a[href='topics/events/subscriptions/high-priority']").Closest("tr")!
                .QuerySelectorAll("td").Select(cell => cell.TextContent.Trim())
                .ShouldBe(["high-priority", "Active", "6", "4", "2", "3", "No"]);
            page.FindAll("table.rules tbody tr")
                .Select(row => string.Join(" | ", row.QuerySelectorAll("td").Select(cell => cell.TextContent.Trim())))
                .ShouldBe(
                [
                    "priority-high | Sql | priority = 'high' | SET routed = 'sql'",
                    "$Default | True | 1=1 | None"
                ], ignoreOrder: true);
        });
    }

    [Fact]
    public void Changing_the_topic_in_the_route_loads_the_new_topic()
    {
        Entities.GetSubscriptionsAsync("events", Arg.Any<CancellationToken>())
            .Returns([new SubscriptionSummary("events", "all", "Active", 3, false, [])]);
        Entities.GetSubscriptionsAsync("audit", Arg.Any<CancellationToken>())
            .Returns([new SubscriptionSummary("audit", "archive", "Active", 5, false, [])]);
        IRenderedComponent<Topic>
            page = Render<Topic>(parameters => parameters.Add(topic => topic.TopicName, "events"));
        page.WaitForAssertion(() => page.Find("a[href='topics/events/subscriptions/all']"));

        page.Render(parameters => parameters.Add(topic => topic.TopicName, "audit"));

        page.WaitForAssertion(() =>
        {
            page.Find("h1").TextContent.ShouldBe("audit");
            page.Find("a[href='topics/audit/subscriptions/archive']");
            page.FindAll("a[href^='topics/events/']").ShouldBeEmpty();
        });
        Messages.Received().CountAsync(EntityAddress.ForSubscription("audit", "archive"), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_load_still_running_for_the_previous_topic_does_not_overwrite_the_new_one()
    {
        TaskCompletionSource<IReadOnlyList<SubscriptionSummary>?> slowEvents = new();
        Entities.GetSubscriptionsAsync("events", Arg.Any<CancellationToken>()).Returns(slowEvents.Task);
        Entities.GetSubscriptionsAsync("audit", Arg.Any<CancellationToken>())
            .Returns([new SubscriptionSummary("audit", "archive", "Active", 5, false, [])]);
        IRenderedComponent<Topic>
            page = Render<Topic>(parameters => parameters.Add(topic => topic.TopicName, "events"));

        page.Render(parameters => parameters.Add(topic => topic.TopicName, "audit"));
        page.WaitForAssertion(() => page.Find("a[href='topics/audit/subscriptions/archive']"));
        await page.InvokeAsync(() =>
            slowEvents.SetResult([new SubscriptionSummary("events", "all", "Active", 3, false, [])]));

        page.WaitForAssertion(() =>
        {
            page.Find("a[href='topics/audit/subscriptions/archive']");
            page.FindAll("a[href^='topics/events/']").ShouldBeEmpty();
        });
    }

    [Fact]
    public void Changing_the_topic_in_the_route_loads_the_new_topic_properties()
    {
        Entities.GetTopicPropertiesAsync("events", Arg.Any<CancellationToken>()).Returns(TopicProperties(100));
        Entities.GetTopicPropertiesAsync("audit", Arg.Any<CancellationToken>()).Returns(TopicProperties(500));
        IRenderedComponent<Topic>
            page = Render<Topic>(parameters => parameters.Add(topic => topic.TopicName, "events"));
        page.WaitForAssertion(() => MaxSize(page).ShouldBe("100"));

        page.Render(parameters => parameters.Add(topic => topic.TopicName, "audit"));

        page.WaitForAssertion(() => MaxSize(page).ShouldBe("500"));
    }

    private static EntityProperties TopicProperties(long maxSize)
    {
        return new EntityProperties
        {
            Kind = EntityKind.Topic, Status = "Active", DefaultMessageTimeToLive = TimeSpan.FromHours(1),
            MaxSizeInMegabytes = maxSize, RequiresDuplicateDetection = false,
            DuplicateDetectionHistoryTimeWindow = TimeSpan.FromMinutes(10)
        };
    }

    private static string MaxSize(IRenderedComponent<Topic> page)
    {
        return page.FindAll(".entity-properties dl.properties dt").Single(term => term.TextContent == "Max size (MB)")
            .NextElementSibling!.TextContent;
    }

    [Fact]
    public void Unknown_topic_shows_not_found_with_a_link_back()
    {
        Entities.GetSubscriptionsAsync("missing", Arg.Any<CancellationToken>())
            .Returns((IReadOnlyList<SubscriptionSummary>?) null);

        IRenderedComponent<Topic> page =
            Render<Topic>(parameters => parameters.Add(topic => topic.TopicName, "missing"));

        page.WaitForAssertion(() =>
        {
            IRenderedComponent<FluentMessageBar> bar = page.FindComponent<FluentMessageBar>();
            bar.Instance.Title.ShouldBe("Topic not found");
            bar.Find("a[href='topics']").TextContent.ShouldBe("Back to topics");
        });
    }

    [Fact]
    public void Subscription_counts_link_to_the_tab_that_lists_them()
    {
        EntityAddress all = EntityAddress.ForSubscription("events", "all");
        Entities.GetSubscriptionsAsync("events", Arg.Any<CancellationToken>())
            .Returns([new SubscriptionSummary("events", "all", "Active", 3, false, [])]);
        Messages.CountAsync(all, Arg.Any<CancellationToken>())
            .Returns(new MessageCounts(new MessageCount(1000, true), MessageCount.Zero, new MessageCount(4, false)));

        IRenderedComponent<Topic> page =
            Render<Topic>(parameters => parameters.Add(topic => topic.TopicName, "events"));

        page.WaitForAssertion(() =>
            page.Find("a[href='topics/events/subscriptions/all']").Closest("tr")!.QuerySelectorAll("td a[aria-label]")
                .Select(link => (link.GetAttribute("href"), link.GetAttribute("aria-label")))
                .ShouldBe([
                    ("topics/events/subscriptions/all", "1004+ messages of events/subscriptions/all"),
                    ("topics/events/subscriptions/all", "1000+ active messages of events/subscriptions/all"),
                    ("topics/events/subscriptions/all/dead-letter", "4 dead letters of events/subscriptions/all")
                ]));
    }

    [Fact]
    public void Topic_page_has_no_breadcrumb()
    {
        IRenderedComponent<Topic> page =
            Render<Topic>(parameters => parameters.Add(topic => topic.TopicName, "events"));

        page.FindAll(".breadcrumbs").ShouldBeEmpty();
        page.FindAll("a[href='topics']").ShouldBeEmpty();
        page.Find("h1").TextContent.ShouldBe("events");
    }

    [Fact]
    public async Task Refresh_is_an_icon_button_disabled_while_loading_that_reads_the_subscriptions_again()
    {
        TaskCompletionSource<MessageCounts> counting = new();
        Entities.GetSubscriptionsAsync("events", Arg.Any<CancellationToken>())
            .Returns([new SubscriptionSummary("events", "all", "Active", 10, false, [])]);
        Messages.CountAsync(Arg.Any<EntityAddress>(), Arg.Any<CancellationToken>()).Returns(counting.Task);
        IRenderedComponent<Topic> page =
            Render<Topic>(parameters => parameters.Add(topic => topic.TopicName, "events"));
        page.WaitForAssertion(() => RefreshButton.Find(page).Instance.Disabled.ShouldBeTrue());

        RefreshButton.ShouldBeAnIconButtonNamedRefresh(RefreshButton.Find(page));
        counting.SetResult(new MessageCounts(MessageCount.Zero, MessageCount.Zero, MessageCount.Zero));
        page.WaitForAssertion(() => RefreshButton.Find(page).Instance.Disabled.ShouldBeFalse());
        IRenderedComponent<FluentButton> refresh = RefreshButton.Find(page);
        await page.InvokeAsync(() => refresh.Instance.OnClick.InvokeAsync());

        await Entities.Received(2).GetSubscriptionsAsync("events", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_send_to_the_topic_closes_the_panel_and_shows_a_toast_naming_the_topic()
    {
        Entities.GetSubscriptionsAsync("events", Arg.Any<CancellationToken>())
            .Returns([new SubscriptionSummary("events", "all", "Active", 0, false, [])]);
        UseRenderer();
        IRenderedComponent<FluentToastProvider> toasts = RenderToasts();
        IRenderedComponent<Topic> page =
            Render<Topic>(parameters => parameters.Add(topic => topic.TopicName, "events"));
        page.WaitForAssertion(() => page.Find("a[href='topics/events/subscriptions/all']"));
        await page.InvokeAsync(() => Button(page, "Send to topic").Instance.OnClick.InvokeAsync());
        IRenderedComponent<SendPanel> dialog = page.FindComponent<SendPanel>();
        await page.InvokeAsync(() =>
            dialog.FindComponent<FluentTextArea>().Instance.ValueChanged.InvokeAsync("{\"orderId\":7}"));

        await page.InvokeAsync(() => Button(dialog, "Send").Instance.OnClick.InvokeAsync());

        page.WaitForAssertion(() =>
        {
            page.FindComponents<SendPanel>().ShouldBeEmpty();
            page.FindAll(".action-result").ShouldBeEmpty();
        });
        toasts.WaitForAssertion(() =>
        {
            toasts.Markup.ShouldContain("Message sent");
            toasts.Markup.ShouldContain("Sent a message to topic events.");
        });
    }

    [Fact]
    public async Task Opening_another_topic_closes_the_send_panel()
    {
        Entities.GetSubscriptionsAsync("events", Arg.Any<CancellationToken>())
            .Returns([new SubscriptionSummary("events", "all", "Active", 0, false, [])]);
        UseRenderer();
        IRenderedComponent<Topic> page =
            Render<Topic>(parameters => parameters.Add(topic => topic.TopicName, "events"));
        page.WaitForAssertion(() => page.Find("a[href='topics/events/subscriptions/all']"));
        await page.InvokeAsync(() => Button(page, "Send to topic").Instance.OnClick.InvokeAsync());
        page.FindComponent<SendPanel>();

        page.Render(parameters => parameters.Add(topic => topic.TopicName, "audit"));

        page.WaitForAssertion(() => page.FindComponents<SendPanel>().ShouldBeEmpty());
    }

    [Fact]
    public async Task A_repeat_run_that_stops_on_an_error_refreshes_the_topic_and_keeps_the_panel_open()
    {
        Entities.GetSubscriptionsAsync("events", Arg.Any<CancellationToken>())
            .Returns([new SubscriptionSummary("events", "all", "Active", 0, false, [])]);
        int sends = 0;
        Messages.SendAsync(Arg.Any<SendTarget>(), Arg.Any<OutgoingMessage>(), Arg.Any<CancellationToken>())
            .Returns(_ => ++sends == 2
                ? throw new ServiceBusException("quota", ServiceBusFailureReason.QuotaExceeded)
                : new SentMessage("id", null));
        UseRenderer();
        IRenderedComponent<Topic> page =
            Render<Topic>(parameters => parameters.Add(topic => topic.TopicName, "events"));
        page.WaitForAssertion(() => page.Find("a[href='topics/events/subscriptions/all']"));
        await page.InvokeAsync(() => Button(page, "Send to topic").Instance.OnClick.InvokeAsync());
        IRenderedComponent<SendPanel> panel = page.FindComponent<SendPanel>();
        await page.InvokeAsync(() => panel.FindComponent<FluentTextArea>().Instance.ValueChanged.InvokeAsync("{}"));
        panel.Find("input.repeat-send").Change(true);
        await page.InvokeAsync(() => panel.FindComponents<FluentTextInput>()
            .Single(input => input.Instance.Label == "Number of messages").Instance.ValueChanged.InvokeAsync("3"));
        int loads = Entities.ReceivedCalls()
            .Count(call => call.GetMethodInfo().Name == nameof(IEntityService.GetSubscriptionsAsync));

        await page.InvokeAsync(() => Button(panel, "Send").Instance.OnClick.InvokeAsync());

        page.WaitForAssertion(() => Entities.ReceivedCalls()
            .Count(call => call.GetMethodInfo().Name == nameof(IEntityService.GetSubscriptionsAsync))
            .ShouldBeGreaterThan(loads));
        page.FindComponents<SendPanel>().ShouldHaveSingleItem();
    }

    private static IRenderedComponent<FluentButton> Button<T>(IRenderedComponent<T> parent, string text)
        where T : class, Microsoft.AspNetCore.Components.IComponent
    {
        return parent.FindComponents<FluentButton>()
            .First(button => button.Find("fluent-button").TextContent.Trim() == text);
    }
}
